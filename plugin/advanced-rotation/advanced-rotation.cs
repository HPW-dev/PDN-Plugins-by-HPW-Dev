// Name: advanced-rotation
// Submenu: Distort
// Author: HPW-Dev
// Title: Advanced Rotation
// Version: 1.1
// Desc: Advanced rotation with gamma0corr & interpolations
// Keywords: rotation
// URL:
// Help:
// Force Aliased Selection
#region UICode
DoubleSliderControl var_degree = 0; // [-180,180] Угол поворота
PanSliderControl var_center = new Vector2Double(0.0,0.0); // Центр поворота
ListBoxControl var_mode = 0; // Интерполяция|бикубическая|билинейная|соседний пиксель
ListBoxControl var_bound_mode = 0; // Обработка краёв|копирование|зеркало|прозрачный
//CheckboxControl var_use_gamma_corr = true; // Гамма-коррекция TODO
#endregion

enum interp_mode { bicubic, bilinear, nearest }

enum bound_mode { copy, mirror, transparent }

static int clamp(int val, int min, int max) {
  if (val < min)
    return min;
  if (val > max)
    return max;
  return val;
}

static double clamp(double val, double min, double max) {
  if (val < min)
    return min;
  if (val > max)
    return max;
  return val;
}

static ColorBgra get_pixel(Surface src, int x, int y,
bound_mode mode, bool gammacorr) {
  switch (mode) {
    default:
    case bound_mode.copy:
      x = clamp(x, 0, src.Width  - 1);
      y = clamp(y, 0, src.Height - 1);
      break;

    case bound_mode.mirror:
      if (x < 0) x *= -1;
      if (y < 0) y *= -1;
      if (x >= src.Width ) x = src.Width  - (x % src.Width ) - 1;
      if (y >= src.Height) y = src.Height - (y % src.Height) - 1;
      break;
    
    case bound_mode.transparent:
      ColorBgra c = src[
        clamp(x, 0, src.Width  - 1),
        clamp(y, 0, src.Height - 1)];
      if (x < 0 || x >= src.Width ) c.A = 0;
      if (y < 0 || y >= src.Height) c.A = 0;
      return c;
  }
  
  if (gammacorr) {

  }
  return src[x, y];
}

static double lerp(double s, double e, double t) { return s + (e - s) * t; }

static double blerp(double c00, double c10, double c01,
double c11, double tx, double ty)
  { return lerp(lerp(c00, c10, tx), lerp(c01, c11, tx), ty); }

static double bcerp(double A, double B, double C, double D, double t) {
	return B + 0.5 * t * (C - A + t * (2.0 * A - 5.0 * B + 4.0 * C - D + t * (3.0 * (B - C) + D - A)));
}

static ColorBgra interp(Surface src, double x, double y,
interp_mode mode, bound_mode bmode, bool gammacorr) {
  switch (mode) {
    default:
    case interp_mode.nearest:
      return get_pixel(src, (int)Math.Floor(x), (int)Math.Floor(y), bmode, gammacorr);

    case interp_mode.bilinear: {
      int gxi = (int)Math.Floor(x);
      int gyi = (int)Math.Floor(y);
      ColorBgra c00 = get_pixel(src, gxi,     gyi,     bmode, gammacorr);
      ColorBgra c10 = get_pixel(src, gxi + 1, gyi,     bmode, gammacorr);
      ColorBgra c01 = get_pixel(src, gxi,     gyi + 1, bmode, gammacorr);
      ColorBgra c11 = get_pixel(src, gxi + 1, gyi + 1, bmode, gammacorr);
      ColorBgra result = new ColorBgra();
      result.B = (byte)blerp((double)c00.B, (double)c10.B, (double)c01.B, (double)c11.B, x - gxi, y - gyi);
      result.G = (byte)blerp((double)c00.G, (double)c10.G, (double)c01.G, (double)c11.G, x - gxi, y - gyi);
      result.R = (byte)blerp((double)c00.R, (double)c10.R, (double)c01.R, (double)c11.R, x - gxi, y - gyi);
      result.A = (byte)blerp((double)c00.A, (double)c10.A, (double)c01.A, (double)c11.A, x - gxi, y - gyi);
      return result;
    } // bilinear

    case interp_mode.bicubic: {
      int xi = (int)Math.Floor(x);
      int yi = (int)Math.Floor(y);
      double xfract = x - Math.Floor(x);
      double yfract = y - Math.Floor(y);
    // 16 points:
      // 1st row
      ColorBgra p00 = get_pixel(src, xi - 1, yi - 1, bmode, gammacorr);   
      ColorBgra p10 = get_pixel(src, xi + 0, yi - 1, bmode, gammacorr);   
      ColorBgra p20 = get_pixel(src, xi + 1, yi - 1, bmode, gammacorr);   
      ColorBgra p30 = get_pixel(src, xi + 2, yi - 1, bmode, gammacorr);   
      // 2nd row
      ColorBgra p01 = get_pixel(src, xi - 1, yi + 0, bmode, gammacorr);
      ColorBgra p11 = get_pixel(src, xi + 0, yi + 0, bmode, gammacorr);
      ColorBgra p21 = get_pixel(src, xi + 1, yi + 0, bmode, gammacorr);
      ColorBgra p31 = get_pixel(src, xi + 2, yi + 0, bmode, gammacorr);
      // 3rd row
      ColorBgra p02 = get_pixel(src, xi - 1, yi + 1, bmode, gammacorr);
      ColorBgra p12 = get_pixel(src, xi + 0, yi + 1, bmode, gammacorr);
      ColorBgra p22 = get_pixel(src, xi + 1, yi + 1, bmode, gammacorr);
      ColorBgra p32 = get_pixel(src, xi + 2, yi + 1, bmode, gammacorr);
      // 4th row
      ColorBgra p03 = get_pixel(src, xi - 1, yi + 2, bmode, gammacorr);
      ColorBgra p13 = get_pixel(src, xi + 0, yi + 2, bmode, gammacorr);
      ColorBgra p23 = get_pixel(src, xi + 1, yi + 2, bmode, gammacorr);
      ColorBgra p33 = get_pixel(src, xi + 2, yi + 2, bmode, gammacorr);
      ColorBgra result = new ColorBgra();
    // interpolate bi-cubically:
      // c0
      double b0 = bcerp(p00.B, p10.B, p20.B, p30.B, xfract);
      double g0 = bcerp(p00.G, p10.G, p20.G, p30.G, xfract);
      double r0 = bcerp(p00.R, p10.R, p20.R, p30.R, xfract);
      // c1
      double b1 = bcerp(p01.B, p11.B, p21.B, p31.B, xfract);
      double g1 = bcerp(p01.G, p11.G, p21.G, p31.G, xfract);
      double r1 = bcerp(p01.R, p11.R, p21.R, p31.R, xfract);
      // c2
      double b2 = bcerp(p02.B, p12.B, p22.B, p32.B, xfract);
      double g2 = bcerp(p02.G, p12.G, p22.G, p32.G, xfract);
      double r2 = bcerp(p02.R, p12.R, p22.R, p32.R, xfract);
      // c3
      double b3 = bcerp(p03.B, p13.B, p23.B, p33.B, xfract);
      double g3 = bcerp(p03.G, p13.G, p23.G, p33.G, xfract);
      double r3 = bcerp(p03.R, p13.R, p23.R, p33.R, xfract);
      // release
      double b = bcerp(b0, b1, b2, b3, yfract);
      double g = bcerp(g0, g1, g2, g3, yfract);
      double r = bcerp(r0, r1, r2, r3, yfract);
      result.B = (byte)clamp(b, 0.0, 255.0);
      result.G = (byte)clamp(g, 0.0, 255.0);
      result.R = (byte)clamp(r, 0.0, 255.0);
      result.A = p11.A;
      return result;
    } // bicubic
  } // switch interp mode
}

double deg2rad(double deg) {
	double K = Math.PI / 180.0;
	return deg * K;
}

void PreRender(Surface dst, Surface src) {}

unsafe void Render(Surface dst, Surface src, Rectangle rect) {
  for (int y = rect.Top; y < rect.Bottom; y++) {
    if (IsCancelRequested) return;
    double mul_x = Math.Cos(deg2rad(var_degree));
    double mul_y = Math.Sin(deg2rad(var_degree));
    double center_x = src.Width  * 0.5 + (src.Width  * var_center.X * 0.5);
    double center_y = src.Height * 0.5 + (src.Height * var_center.Y * 0.5);

    for (int x = rect.Left; x < rect.Right; x++) {
      double rot_x = mul_x * (x - center_x) - mul_y * (y - center_y) + center_x;
      double rot_y = mul_y * (x - center_x) + mul_x * (y - center_y) + center_y;
      var c = interp(src, rot_x, rot_y, (interp_mode)var_mode,
        (bound_mode)var_bound_mode, false/*, var_use_gamma_corr*/);
      /* if (var_use_gamma_corr)
        c = (c); TODO */
      dst[x,y] = c;
    }
  }
}
