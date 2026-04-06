// Name: Posterization
// Submenu: Distort
// Author: HPW-Dev
// Title: TV ringing artifact
// Version: 1.0
// Desc: NTSC color ringing effect
// Keywords: TV|NTSC|Ringing
// URL: https://github.com/HPW-dev/PDN-Plugins-by-HPW-Dev
// Help: hpwdev0@gmail.com
// Force Single Threaded

#region UICode
CheckboxControl use_gamma_corr = false; // use gamma correction
DoubleSliderControl g_gamma = 1; // [0,3] Gamma
DoubleSliderControl r_coeff = 0.296952; // [0,1] R coef
DoubleSliderControl g_coeff = 0.586612; // [0,1] G coef
DoubleSliderControl b_coeff = 0.114436; // [0,1] B coef
DoubleSliderControl g_cutoff = 2.2; // [0.001,2.2] Cutoff
DoubleSliderControl g_resonance = 0.773; // [0.01,0.99] Resonance
#endregion

public static double clamp(double val, double min, double max) {
  if (val < min)
    val = min;
  if (val > max)
    val = max;
  return val;
}

// Гамма-коррекция (линейный → sRGB)
unsafe static double linear_to_srgb(double c) {
  return (c <= 0.0031308)
    ? (12.92 * c)
    : (1.055 * Math.Pow(c, 1.0 / 2.4) - 0.055);
}

unsafe static double srgb_to_linear(double c) {
  return (c <= 0.04045)
    ? (c / 12.92)
    : (Math.Pow((c + 0.055) / 1.055, 2.4));
}

class sRGB {
  public double r, g, b;

  unsafe public sRGB(double r_ = 0, double g_ = 0, double b_ = 0) {
    r = r_;
    g = g_;
    b = b_;
  }

  unsafe public sRGB(ColorBgra src, bool use_gamma_corr) {
    if (use_gamma_corr) {
      r = srgb_to_linear(src.R / 255.0);
      g = srgb_to_linear(src.G / 255.0);
      b = srgb_to_linear(src.B / 255.0);
    } else {
      r = src.R / 255.0;
      g = src.G / 255.0;
      b = src.B / 255.0;
    }
  }

  unsafe public ColorBgra bgra(bool use_gamma_corr) {
    var ret = new ColorBgra();
    if (use_gamma_corr) {
      ret.B = (byte)clamp(linear_to_srgb(b) * 255.0, 0, 255.0);
      ret.G = (byte)clamp(linear_to_srgb(g) * 255.0, 0, 255.0);
      ret.R = (byte)clamp(linear_to_srgb(r) * 255.0, 0, 255.0);
    } else {
      ret.B = (byte)clamp(b * 255.0, 0, 255.0);
      ret.G = (byte)clamp(g * 255.0, 0, 255.0);
      ret.R = (byte)clamp(r * 255.0, 0, 255.0);
    }
    ret.A = 0xFF;
    return ret;
  }
}; // sRGB

unsafe double desaturate(sRGB srgb, double rc, double gc, double bc) {
  return srgb.r * rc + srgb.g * gc + srgb.b * bc;
}

class CompositeContext {
  public double luma_state = 0;
  public double luma_velocity = 0;
  public int pixel_x = 0; // Текущая позиция в строке для фазы
};

/* Симуляция "грязного" композита с цветовыми артефактами
 * @param input_luma Яркость пикселя (0.0 или 1.0 для CGA ч/б режима) */
unsafe sRGB to_composite_with_artifacts(double input_luma, CompositeContext ctx,
double cutoff, double resonance) {
    double delta = input_luma - ctx.luma_state;
    ctx.luma_velocity += delta * cutoff;
    ctx.luma_velocity *= (1.0 - cutoff * (1.0 - resonance));
    ctx.luma_state += ctx.luma_velocity;

    // 2. Генерируем "ложный" цвет из-за резких переходов
    // В NTSC фаза меняется каждые 90 градусов (4 пикселя на цикл в CGA)
    double phase = (ctx.pixel_x % 4) * (Math.PI / 2.0);
    
    // "Ловим" высокочастотный шум (резкие перепады яркости)
    // Чем резче переход, тем сильнее артефакт
    double high_freq_noise = Math.Abs(ctx.luma_velocity); 
    
    // Имитируем демодуляцию: превращаем фазу в смещение каналов
    double art_r = Math.Sin(phase) * high_freq_noise * 0.8;
    double art_b = Math.Cos(phase) * high_freq_noise * 0.8;
    double art_g = - (art_r + art_b) * 0.3; // Зеленый обычно противофазен

    ctx.pixel_x++;

    // Смешиваем базовую яркость (Luma) с артефактным цветом (Chroma)
    var ret = new sRGB();
    ret.r = ctx.luma_state + art_r;
    ret.g = ctx.luma_state + art_g;
    ret.b = ctx.luma_state + art_b;

    return ret;
}

unsafe double gamma(double src, double power) {
  return Math.Pow(src, 1.0 / power);
}

unsafe ColorBgra32 process_color(ColorBgra32 src, CompositeContext ctx) {
  var srgb = new sRGB(src, use_gamma_corr);
  var luma = desaturate(srgb, r_coeff, g_coeff, b_coeff);
  luma = gamma(luma, g_gamma);
  srgb = to_composite_with_artifacts(luma, ctx, g_cutoff, g_resonance);
  var ret = srgb.bgra(use_gamma_corr);
  ret.A = src.A;
  return ret;
}

protected override void OnRender(IBitmapEffectOutput output) {
  using IEffectInputBitmap<ColorBgra32> sourceBitmap = Environment.GetSourceBitmapBgra32();
  using IBitmapLock<ColorBgra32> sourceLock = sourceBitmap.Lock(new RectInt32(0, 0, sourceBitmap.Size));
  RegionPtr<ColorBgra32> sourceRegion = sourceLock.AsRegionPtr();

  RectInt32 outputBounds = output.Bounds;
  using IBitmapLock<ColorBgra32> outputLock = output.LockBgra32();
  RegionPtr<ColorBgra32> outputSubRegion = outputLock.AsRegionPtr();
  var outputRegion = outputSubRegion.OffsetView(-outputBounds.Location);

  var ctx = new CompositeContext();

  for (int y = outputBounds.Top; y < outputBounds.Bottom; ++y) {
    if (IsCancelRequested) return;

    for (int x = outputBounds.Left; x < outputBounds.Right; ++x)
      outputRegion[x,y] = process_color(sourceRegion[x,y], ctx);
  }
}
