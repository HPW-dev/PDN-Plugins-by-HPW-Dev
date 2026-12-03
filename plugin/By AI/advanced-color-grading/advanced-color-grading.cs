// Name: Advanced Color Grading
// Submenu: Adjustments
// Author: Google AI
// Title: Advanced Color Grading
// Version: 1.0
// Desc: Гамма, яркость и контраст в различных цветовых пространствах с тон-маппингом
// Keywords: gamma|brightness|contrast|oklch|lch|xyz|yuv|tonemap
// URL:
#region UICode
DoubleSliderControl Gamma = 1.0; // [0.1, 5.0] Гамма
DoubleSliderControl Brightness = 0.0; // [-1.0, 1.0] Яркость
DoubleSliderControl Contrast = 1.0; // [0.0, 3.0] Контраст
ListBoxControl ColorSpace = 0; // Цветовое пространство|sRGB (Гамма-сжатый)|Linear RGB|YUV (BT.709)|XYZ (D65)|CIE LCh|OKLCh
ListBoxControl ToneMapper = 0; // Тон-маппинг|Нет (Clamp)|Reinhard|Reinhard Extended|ACES Filmic
#endregion

#region Enums
enum ColorSpaceMode
{
    sRGB = 0,
    LinearRGB = 1,
    YUV = 2,
    XYZ = 3,
    LCh = 4,
    OKLCh = 5
}

enum ToneMapperMode
{
    None = 0,
    Reinhard = 1,
    ReinhardExtended = 2,
    ACES = 3
}
#endregion

#region Double Color Structs
public readonly struct ColorRGB
{
    public readonly double R, G, B;
    public ColorRGB(double r, double g, double b) { R = r; G = g; B = b; }
}

public readonly struct ColorYUV
{
    public readonly double Y, U, V;
    public ColorYUV(double y, double u, double v) { Y = y; U = u; V = v; }
}

public readonly struct ColorXYZ
{
    public readonly double X, Y, Z;
    public ColorXYZ(double x, double y, double z) { X = x; Y = y; Z = z; }
}

public readonly struct ColorLCh
{
    public readonly double L, C, h;
    public ColorLCh(double l, double c, double hRad) { L = l; C = c; h = hRad; }
}
#endregion

// Основной метод рендеринга (Paint.NET 5.0+ автоматически распараллеливает вызовы по тайлам)
protected override unsafe void OnRender(IBitmapEffectOutput output)
{
    using IEffectInputBitmap<ColorBgra32> sourceBitmap = Environment.GetSourceBitmapBgra32();
    using IBitmapLock<ColorBgra32> sourceLock = sourceBitmap.Lock(output.Bounds);
    using IBitmapLock<ColorBgra32> outputLock = output.LockBgra32();

    RegionPtr<ColorBgra32> srcRegion = sourceLock.AsRegionPtr();
    RegionPtr<ColorBgra32> dstRegion = outputLock.AsRegionPtr();

    ColorSpaceMode space = (ColorSpaceMode)ColorSpace;
    ToneMapperMode tonemap = (ToneMapperMode)ToneMapper;

    double gamma = Gamma;
    double brightness = Brightness;
    double contrast = Contrast;

    int width = output.Bounds.Width;
    int height = output.Bounds.Height;

    for (int y = 0; y < height; y++)
    {
        if (IsCancelRequested) return;

        // Получаем прямые unsafe-указатели на начало текущей строки
        ColorBgra32* srcPtr = srcRegion.Rows[y].Ptr;
        ColorBgra32* dstPtr = dstRegion.Rows[y].Ptr;

        for (int x = 0; x < width; x++)
        {
            ColorBgra32 pixel = *srcPtr;

            // 1. Нормализация sRGB в double [0..1]
            ColorRGB c = new ColorRGB(pixel.R / 255.0, pixel.G / 255.0, pixel.B / 255.0);

            // 2. Перевод в целевое пространство -> Обработка -> Возврат в sRGB
            switch (space)
            {
                case ColorSpaceMode.sRGB:
                    c = new ColorRGB(
                        ApplyAdjustments(c.R, gamma, brightness, contrast),
                        ApplyAdjustments(c.G, gamma, brightness, contrast),
                        ApplyAdjustments(c.B, gamma, brightness, contrast)
                    );
                    break;

                case ColorSpaceMode.LinearRGB:
                    c = SrgbToLinear(c);
                    c = new ColorRGB(
                        ApplyAdjustments(c.R, gamma, brightness, contrast),
                        ApplyAdjustments(c.G, gamma, brightness, contrast),
                        ApplyAdjustments(c.B, gamma, brightness, contrast)
                    );
                    c = LinearToSrgb(c);
                    break;

                case ColorSpaceMode.YUV:
                    ColorYUV yuv = SrgbToYuv(c);
                    // В YUV корректируем только яркостный канал Y (цветность U, V не искажается)
                    double newY = ApplyAdjustments(yuv.Y, gamma, brightness, contrast);
                    c = YuvToSrgb(new ColorYUV(newY, yuv.U, yuv.V));
                    break;

                case ColorSpaceMode.XYZ:
                    ColorXYZ xyz = LinearToXyz(SrgbToLinear(c));
                    // В XYZ координата Y отвечает за относительную яркость (Luminance)
                    double adjY = ApplyAdjustments(xyz.Y, gamma, brightness, contrast);
                    // Масштабируем X и Z пропорционально изменению Y для сохранения хроматичности
                    double scale = xyz.Y > 1e-7 ? (adjY / xyz.Y) : 0.0;
                    xyz = new ColorXYZ(xyz.X * scale, adjY, xyz.Z * scale);
                    c = LinearToSrgb(XyzToLinear(xyz));
                    break;

                case ColorSpaceMode.LCh:
                    ColorLCh lch = XyzToCieLch(LinearToXyz(SrgbToLinear(c)));
                    // L в CIE LCh лежит в диапазоне [0..100], нормализуем к [0..1] для расчётов
                    double normL = lch.L / 100.0;
                    double newL = ApplyAdjustments(normL, gamma, brightness, contrast) * 100.0;
                    c = LinearToSrgb(XyzToLinear(CieLchToXyz(new ColorLCh(newL, lch.C, lch.h))));
                    break;

                case ColorSpaceMode.OKLCh:
                    ColorLCh oklch = LinearToOklch(SrgbToLinear(c));
                    // L в OKLCh уже находится в диапазоне [0..1]
                    double newOkL = ApplyAdjustments(oklch.L, gamma, brightness, contrast);
                    c = LinearToSrgb(OklchToLinear(new ColorLCh(newOkL, oklch.C, oklch.h)));
                    break;
            }

            // 3. Применение Тон-маппера
            switch (tonemap)
            {
                case ToneMapperMode.None:
                    break;
                case ToneMapperMode.Reinhard:
                    c = ToneMapReinhard(c);
                    break;
                case ToneMapperMode.ReinhardExtended:
                    c = ToneMapReinhardExtended(c, 2.5);
                    break;
                case ToneMapperMode.ACES:
                    c = ToneMapACES(c);
                    break;
            }

            // 4. Запись результата с защитой от выхода за пределы [0..255]
            *dstPtr = ColorBgra32.FromBgra(
                ClampToByte(c.B * 255.0),
                ClampToByte(c.G * 255.0),
                ClampToByte(c.R * 255.0),
                pixel.A
            );

            srcPtr++;
            dstPtr++;
        }
    }
}

#region Adjustments & ToneMappers
private static double ApplyAdjustments(double val, double gamma, double brightness, double contrast)
{
    // Защита от NaN при возведении отрицательных чисел в дробную степень
    double v = val > 0.0 ? Math.Pow(val, 1.0 / gamma) : val;
    // Контраст относительно середины (0.5) + Яркость
    v = (v - 0.5) * contrast + 0.5 + brightness;
    return v;
}

private static ColorRGB ToneMapReinhard(ColorRGB c)
{
    return new ColorRGB(
        c.R > 0 ? c.R / (1.0 + c.R) : 0.0,
        c.G > 0 ? c.G / (1.0 + c.G) : 0.0,
        c.B > 0 ? c.B / (1.0 + c.B) : 0.0
    );
}

private static ColorRGB ToneMapReinhardExtended(ColorRGB c, double maxWhite)
{
    double w2 = maxWhite * maxWhite;
    double Map(double x) => x > 0 ? (x * (1.0 + x / w2)) / (1.0 + x) : 0.0;
    return new ColorRGB(Map(c.R), Map(c.G), Map(c.B));
}

private static ColorRGB ToneMapACES(ColorRGB c)
{
    double Map(double x)
    {
        if (x <= 0.0) return 0.0;
        const double a = 2.51, b = 0.03, cc = 2.43, d = 0.59, e = 0.14;
        return (x * (a * x + b)) / (x * (cc * x + d) + e);
    }
    return new ColorRGB(Map(c.R), Map(c.G), Map(c.B));
}

private static byte ClampToByte(double val)
{
    if (double.IsNaN(val) || val <= 0.0) return 0;
    if (val >= 255.0) return 255;
    return (byte)Math.Round(val);
}
#endregion

#region Color Space Conversions
private static ColorRGB SrgbToLinear(ColorRGB c)
{
    double ToLin(double u) => u <= 0.04045 ? u / 12.92 : Math.Pow((u + 0.055) / 1.055, 2.4);
    return new ColorRGB(ToLin(c.R), ToLin(c.G), ToLin(c.B));
}

private static ColorRGB LinearToSrgb(ColorRGB c)
{
    double ToSrgb(double u)
    {
        if (u <= 0.0) return 0.0;
        return u <= 0.0031308 ? 12.92 * u : 1.055 * Math.Pow(u, 1.0 / 2.4) - 0.055;
    }
    return new ColorRGB(ToSrgb(c.R), ToSrgb(c.G), ToSrgb(c.B));
}

// YUV (Rec. 709)
private static ColorYUV SrgbToYuv(ColorRGB c)
{
    double y = 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;
    double u = -0.1146 * c.R - 0.3854 * c.G + 0.5000 * c.B;
    double v = 0.5000 * c.R - 0.4542 * c.G - 0.0458 * c.B;
    return new ColorYUV(y, u, v);
}

private static ColorRGB YuvToSrgb(ColorYUV yuv)
{
    double r = yuv.Y + 1.5748 * yuv.V;
    double g = yuv.Y - 0.1873 * yuv.U - 0.4681 * yuv.V;
    double b = yuv.Y + 1.8556 * yuv.U;
    return new ColorRGB(r, g, b);
}

// XYZ (D65)
private static ColorXYZ LinearToXyz(ColorRGB c)
{
    double x = 0.4124564 * c.R + 0.3575761 * c.G + 0.1804375 * c.B;
    double y = 0.2126729 * c.R + 0.7151522 * c.G + 0.0721750 * c.B;
    double z = 0.0193339 * c.R + 0.1191920 * c.G + 0.9503041 * c.B;
    return new ColorXYZ(x, y, z);
}

private static ColorRGB XyzToLinear(ColorXYZ xyz)
{
    double r =  3.2404542 * xyz.X - 1.5371385 * xyz.Y - 0.4985314 * xyz.Z;
    double g = -0.9692660 * xyz.X + 1.8760108 * xyz.Y + 0.0415560 * xyz.Z;
    double b =  0.0556434 * xyz.X - 0.2040259 * xyz.Y + 1.0572252 * xyz.Z;
    return new ColorRGB(r, g, b);
}

// CIE LCh (через CIE Lab D65)
private static ColorLCh XyzToCieLch(ColorXYZ xyz)
{
    const double Xn = 0.95047, Yn = 1.00000, Zn = 1.08883;
    double F(double t) => t > 0.008856 ? Math.Cbrt(t) : (7.787 * t) + (16.0 / 116.0);

    double fx = F(xyz.X / Xn);
    double fy = F(xyz.Y / Yn);
    double fz = F(xyz.Z / Zn);

    double L = 116.0 * fy - 16.0;
    double a = 500.0 * (fx - fy);
    double b = 200.0 * (fy - fz);
  double C = Math.Sqrt(a * a + b * b);
  double h = Math.Atan2(b, a);
  return new ColorLCh(L, C, h);
}

private static ColorXYZ CieLchToXyz(ColorLCh lch)
{
  const double Xn = 0.95047, Yn = 1.00000, Zn = 1.08883;
  double a = lch.C * Math.Cos(lch.h);
  double b = lch.C * Math.Sin(lch.h);
  double fy = (lch.L + 16.0) / 116.0;
  double fx = a / 500.0 + fy;
  double fz = fy - b / 200.0;

  double Finv(double t)
  {
    double t3 = t * t * t;
    return t3 > 0.008856 ? t3 : (t - 16.0 / 116.0) / 7.787;
  }

  return new ColorXYZ(Xn * Finv(fx), Yn * Finv(fy), Zn * Finv(fz));
}

// OKLCh (через OKLab Бьёрна Оттоссона)
private static ColorLCh LinearToOklch(ColorRGB c)
{
  double l = 0.4122214708 * c.R + 0.5363325363 * c.G + 0.0514459929 * c.B;
  double m = 0.2119034982 * c.R + 0.6806995451 * c.G + 0.1073969566 * c.B;
  double s = 0.0883024619 * c.R + 0.2817188376 * c.G + 0.6299787005 * c.B;
  double l_ = Math.Cbrt(l);
  double m_ = Math.Cbrt(m);
  double s_ = Math.Cbrt(s);
  double L = 0.2104542553 * l_ + 0.7936177850 * m_ - 0.0040720468 * s_;
  double a = 1.9779984951 * l_ - 2.4285922050 * m_ + 0.4505937099 * s_;
  double b = 0.0259040371 * l_ + 0.7827717662 * m_ - 0.8086757660 * s_;
  double C = Math.Sqrt(a * a + b * b);
  double h = Math.Atan2(b, a);
  return new ColorLCh(L, C, h);
}

private static ColorRGB OklchToLinear(ColorLCh oklch)
{
  double a = oklch.C * Math.Cos(oklch.h);
  double b = oklch.C * Math.Sin(oklch.h);
  double l_ = oklch.L + 0.3963377774 * a + 0.2158037573 * b;
  double m_ = oklch.L - 0.1055613458 * a - 0.0638541728 * b;
  double s_ = oklch.L - 0.0894841775 * a - 1.2914855480 * b;
  double l = l_ * l_ * l_;
  double m = m_ * m_ * m_;
  double s = s_ * s_ * s_;
  double r = +4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s;
  double g = -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s;
  double bl = -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s;
  return new ColorRGB(r, g, bl);
}
#endregion