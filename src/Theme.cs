// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace WindowDockHub
{
    public static class UiFonts
    {
        public const string FallbackChain = "LXGW WenKai Lite, LXGW WenKai Screen, LXGW WenKai, Microsoft YaHei UI, Segoe UI";
        public const double TitleSize = 20.5;
        public const double PageTitleSize = 18.0;
        public const double SectionSize = 15.5;
        public const double BodySize = 15.0;
        public const double SubSize = 14.0;
        public const double CaptionSize = 13.5;
        public const double BodyLineHeight = 23.0;
        public const double SubLineHeight = 21.5;

        private static readonly object _sync = new object();
        private static bool _initialized;
        private static FontFamily _primary;
        private static string _xamlValue;

        public static FontFamily Primary
        {
            get
            {
                EnsureInitialized();
                return _primary;
            }
        }

        public static string XamlFontFamilyValue
        {
            get
            {
                EnsureInitialized();
                return _xamlValue;
            }
        }

        public static void ApplyTextOptions(DependencyObject target)
        {
            if (target == null) return;
            TextOptions.SetTextRenderingMode(target, TextRenderingMode.Grayscale);
            TextOptions.SetTextFormattingMode(target, TextFormattingMode.Display);
            FrameworkElement fe = target as FrameworkElement;
            if (fe != null)
            {
                fe.UseLayoutRounding = true;
                fe.SnapsToDevicePixels = true;
            }
        }

        private static void EnsureInitialized()
        {
            if (_initialized) return;
            lock (_sync)
            {
                if (_initialized) return;
                FontFamily family = null;
                string xamlVal = FallbackChain;
                try
                {
                    string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                    string fontsDir = System.IO.Path.Combine(baseDir, "Fonts");
                    string ttfRegular = System.IO.Path.Combine(fontsDir, "LXGWWenKaiLite-Regular.ttf");
                    string ttfMedium = System.IO.Path.Combine(fontsDir, "LXGWWenKaiLite-Medium.ttf");
                    string ttfLegacy = System.IO.Path.Combine(fontsDir, "LXGWWenKaiScreen.ttf");
                    if (System.IO.File.Exists(ttfRegular) || System.IO.File.Exists(ttfMedium) || System.IO.File.Exists(ttfLegacy))
                    {
                        string dirWithSlash = fontsDir.TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar;
                        Uri dirUri = new Uri(dirWithSlash, UriKind.Absolute);
                        string detectedName = null;
                        foreach (FontFamily ff in Fonts.GetFontFamilies(dirUri))
                        {
                            string src = ff.Source ?? string.Empty;
                            int hashIdx = src.IndexOf('#');
                            string candidate = (hashIdx >= 0 && hashIdx + 1 < src.Length) ? src.Substring(hashIdx + 1) : src;
                            if (!string.IsNullOrWhiteSpace(candidate))
                            {
                                string trimmed = candidate.Trim();
                                if (trimmed.IndexOf("WenKai Lite", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    detectedName = trimmed;
                                    break;
                                }
                                if (detectedName == null) detectedName = trimmed;
                            }
                        }
                        if (string.IsNullOrEmpty(detectedName))
                            detectedName = "LXGW WenKai Lite";

                        string chain = "./#" + detectedName + ", " + FallbackChain;
                        family = new FontFamily(dirUri, chain);
                        string absUri = dirUri.AbsoluteUri;
                        if (!absUri.EndsWith("/")) absUri += "/";
                        xamlVal = absUri + "#" + detectedName + ", " + FallbackChain;
                    }
                }
                catch { }

                if (family == null)
                {
                    family = new FontFamily(FallbackChain);
                    xamlVal = FallbackChain;
                }

                _primary = family;
                _xamlValue = xamlVal;
                _initialized = true;
            }
        }
    }

    public class UiPalette
    {
        public bool IsDark;
        public bool EnableGlow;
        public Color ShadowColor;
        public double ShadowOpacity;
        public double ShadowBlur;
        public double ShadowDepth;
        public Color GlowBlueColor;

        public SolidColorBrush Rail;
        public SolidColorBrush OuterGlassTint;
        public SolidColorBrush CapsuleBg;
        public LinearGradientBrush CapsuleRimBrush;
        public SolidColorBrush OuterRimBrush;
        public SolidColorBrush AvatarDiscBg;
        public SolidColorBrush AvatarDiscBorder;
        public SolidColorBrush PlusDiscBg;
        public LinearGradientBrush DialogRimBrush;
        public SolidColorBrush Paper;
        public SolidColorBrush Muted;
        public SolidColorBrush RailHover;
        public SolidColorBrush Hover;
        public SolidColorBrush Ink;
        public SolidColorBrush Minor;
        public SolidColorBrush RailIcon;
        public SolidColorBrush Accent;
        public SolidColorBrush OnAccent;
        public SolidColorBrush Indicator;
        public SolidColorBrush Divider;
        public SolidColorBrush Danger;
        public SolidColorBrush ActiveCardTint;
        public SolidColorBrush SwitchOffTrack;
        public SolidColorBrush SwitchOffKnob;
        public SolidColorBrush Success;
        public SolidColorBrush Warning;
        public SolidColorBrush MenuBorder;
        public SolidColorBrush SidebarBadgeStroke;
        public SolidColorBrush HoverRailBadgeStroke;
        public SolidColorBrush CardBadgeStroke;
        public SolidColorBrush BadgeOnline;
        public SolidColorBrush BadgeOffline;
        public SolidColorBrush BadgeWaiting;
        public SolidColorBrush BadgeDone;
        public SolidColorBrush BadgeTun;
        public SolidColorBrush BadgeProxyOff;
        public SolidColorBrush BadgeSpinnerArc;
        public SolidColorBrush BadgeSpinnerTrack;

        public LinearGradientBrush PrimaryBtnBg;
        public LinearGradientBrush PrimaryBtnHoverBg;
        public LinearGradientBrush PrimaryBtnPressedBg;
        public SolidColorBrush PrimaryBtnBorder;
        public SolidColorBrush PrimaryBtnFg;
        public SolidColorBrush SecondaryBtnBg;
        public SolidColorBrush SecondaryBtnHoverBg;
        public SolidColorBrush SecondaryBtnPressedBg;
        public SolidColorBrush SecondaryBtnBorder;
        public LinearGradientBrush ThemeCardActiveBg;
        public SolidColorBrush ThemeCardActiveBorder;
        public SolidColorBrush ThemeCardActiveFg;
        public SolidColorBrush ThemeCardIdleBg;
        public SolidColorBrush ThemeCardIdleBorder;
        public SolidColorBrush InputBg;
        public SolidColorBrush InputBorder;
        public SolidColorBrush InputHoverBorder;
        public SolidColorBrush InputFocusBorder;

        public static SolidColorBrush Brush(string hex)
        {
            Color c = (Color)ColorConverter.ConvertFromString(hex);
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static SolidColorBrush BrushA(string hex, double alpha)
        {
            Color c = (Color)ColorConverter.ConvertFromString(hex);
            byte a = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(alpha * 255.0)));
            SolidColorBrush b = new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B));
            b.Freeze();
            return b;
        }

        private static LinearGradientBrush GradBrush(string startHex, double startA, string endHex, double endA)
        {
            return GradBrush(startHex, startA, endHex, endA, new Point(0, 0), new Point(1, 1));
        }

        private static LinearGradientBrush GradBrush(string startHex, double startA, string endHex, double endA, Point pStart, Point pEnd)
        {
            Color c1 = (Color)ColorConverter.ConvertFromString(startHex);
            Color c2 = (Color)ColorConverter.ConvertFromString(endHex);
            byte a1 = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(startA * 255.0)));
            byte a2 = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(endA * 255.0)));
            LinearGradientBrush lgb = new LinearGradientBrush(
                Color.FromArgb(a1, c1.R, c1.G, c1.B),
                Color.FromArgb(a2, c2.R, c2.G, c2.B),
                pStart,
                pEnd);
            lgb.Freeze();
            return lgb;
        }

        public static UiPalette ForDark(bool dark)
        {
            return ForDark(dark, true);
        }

        public static UiPalette ForDark(bool dark, bool enableGlow)
        {
            UiPalette p = new UiPalette();
            p.IsDark = dark;
            p.EnableGlow = enableGlow;
            p.GlowBlueColor = Color.FromRgb(0x3B, 0x82, 0xF6);
            if (dark)
            {
                p.ShadowColor = Color.FromRgb(0, 0, 0);
                p.ShadowOpacity = 0.42;
                p.ShadowBlur = 16;
                p.ShadowDepth = 4;

                p.Rail = Brush("#292929");
                p.OuterGlassTint = BrushA("#12151C", 0.56);
                p.CapsuleBg = BrushA("#222630", 0.48);
                p.CapsuleRimBrush = GradBrush("#FFFFFF", 0.28, "#FFFFFF", 0.08);
                p.OuterRimBrush = BrushA("#FFFFFF", 0.16);
                p.AvatarDiscBg = BrushA("#323642", 0.88);
                p.AvatarDiscBorder = BrushA("#FFFFFF", 0.14);
                p.PlusDiscBg = BrushA("#FFFFFF", 0.08);
                p.DialogRimBrush = GradBrush("#FFFFFF", 0.22, "#FFFFFF", 0.08);
                p.Paper = Brush("#242424");
                p.Muted = Brush("#2A2A2A");
                p.RailHover = BrushA("#FFFFFF", 0.13);
                p.Hover = Brush("#343434");
                p.Ink = Brush("#F2F2F2");
                p.Minor = Brush("#BDBDBD");
                p.RailIcon = Brush("#D0D0D0");
                p.Accent = Brush("#AABFFF");
                p.OnAccent = Brush("#171717");
                p.Indicator = Brush("#AABFFF");
                p.Divider = BrushA("#FFFFFF", 0.12);
                p.Danger = Brush("#FF9BAD");
                p.ActiveCardTint = Brush("#383C46");
                p.SwitchOffTrack = Brush("#757575");
                p.SwitchOffKnob = Brush("#E4E4E4");
                p.Success = Brush("#34D399");
                p.Warning = Brush("#F59E0B");
                p.MenuBorder = Brush("#383838");
                p.SidebarBadgeStroke = Brush("#1E222B");
                p.HoverRailBadgeStroke = Brush("#24262C");
                p.CardBadgeStroke = Brush("#24262C");
                p.BadgeOnline = Brush("#22C55E");
                p.BadgeOffline = Brush("#6B7280");
                p.BadgeWaiting = Brush("#EAB308");
                p.BadgeDone = Brush("#3B82F6");
                p.BadgeTun = Brush("#3B82F6");
                p.BadgeProxyOff = Brush("#EF4444");
                p.BadgeSpinnerArc = Brush("#60A5FA");
                p.BadgeSpinnerTrack = BrushA("#3B82F6", 0.26);

                p.PrimaryBtnBg = GradBrush("#4F7EF7", 1.0, "#6B96FF", 1.0);
                p.PrimaryBtnHoverBg = GradBrush("#5F8CFF", 1.0, "#7DA3FF", 1.0);
                p.PrimaryBtnPressedBg = GradBrush("#3B6CE0", 1.0, "#5682EE", 1.0);
                p.PrimaryBtnBorder = BrushA("#FFFFFF", 0.22);
                p.PrimaryBtnFg = Brush("#FFFFFF");
                p.SecondaryBtnBg = Brush("#252832");
                p.SecondaryBtnHoverBg = Brush("#303442");
                p.SecondaryBtnPressedBg = Brush("#1F222B");
                p.SecondaryBtnBorder = Brush("#3E424E");
                p.ThemeCardActiveBg = GradBrush("#1E2B48", 1.0, "#273960", 1.0, new Point(0, 0), new Point(0, 1));
                p.ThemeCardActiveBorder = Brush("#5B8AF7");
                p.ThemeCardActiveFg = Brush("#88B4FF");
                p.ThemeCardIdleBg = Brush("#23252C");
                p.ThemeCardIdleBorder = Brush("#343846");
                p.InputBg = Brush("#1E2028");
                p.InputBorder = Brush("#3E424E");
                p.InputHoverBorder = Brush("#555B6E");
                p.InputFocusBorder = Brush("#5B8AF7");
            }
            else
            {
                p.ShadowColor = Color.FromRgb(0x3B, 0x5D, 0x8B);
                p.ShadowOpacity = 0.22;
                p.ShadowBlur = 14;
                p.ShadowDepth = 3;

                p.Rail = Brush("#FFFFFF");
                p.OuterGlassTint = BrushA("#EEF3FA", 0.58);
                p.CapsuleBg = BrushA("#FFFFFF", 0.52);
                p.CapsuleRimBrush = GradBrush("#FFFFFF", 0.85, "#315ECA", 0.22);
                p.OuterRimBrush = BrushA("#1C2B4E", 0.16);
                p.AvatarDiscBg = Brush("#EAF0FA");
                p.AvatarDiscBorder = Brush("#CEDAF0");
                p.PlusDiscBg = BrushA("#315ECA", 0.08);
                p.DialogRimBrush = GradBrush("#FFFFFF", 0.70, "#315ECA", 0.22);
                p.Paper = Brush("#FFFFFF");
                p.Muted = Brush("#E9EFF9");
                p.RailHover = BrushA("#315ECA", 0.12);
                p.Hover = Brush("#E4EDFF");
                p.Ink = Brush("#1C2B4E");
                p.Minor = Brush("#586987");
                p.RailIcon = Brush("#455477");
                p.Accent = Brush("#315ECA");
                p.OnAccent = Brush("#FFFFFF");
                p.Indicator = Brush("#3566D7");
                p.Divider = BrushA("#1C2B4E", 0.12);
                p.Danger = Brush("#C62948");
                p.ActiveCardTint = Brush("#E5EDFF");
                p.SwitchOffTrack = Brush("#8FA0BD");
                p.SwitchOffKnob = Brush("#FFFFFF");
                p.Success = Brush("#10B981");
                p.Warning = Brush("#D97706");
                p.MenuBorder = Brush("#DCE3F0");
                p.SidebarBadgeStroke = Brush("#F4F7FC");
                p.HoverRailBadgeStroke = Brush("#FFFFFF");
                p.CardBadgeStroke = Brush("#FFFFFF");
                p.BadgeOnline = Brush("#22C55E");
                p.BadgeOffline = Brush("#6B7280");
                p.BadgeWaiting = Brush("#EAB308");
                p.BadgeDone = Brush("#3B82F6");
                p.BadgeTun = Brush("#3B82F6");
                p.BadgeProxyOff = Brush("#EF4444");
                p.BadgeSpinnerArc = Brush("#2563EB");
                p.BadgeSpinnerTrack = BrushA("#2563EB", 0.22);

                p.PrimaryBtnBg = GradBrush("#315ECA", 1.0, "#4F7EF7", 1.0);
                p.PrimaryBtnHoverBg = GradBrush("#3C6CE0", 1.0, "#608EFF", 1.0);
                p.PrimaryBtnPressedBg = GradBrush("#254EB3", 1.0, "#3D6CE0", 1.0);
                p.PrimaryBtnBorder = BrushA("#FFFFFF", 0.35);
                p.PrimaryBtnFg = Brush("#FFFFFF");
                p.SecondaryBtnBg = Brush("#EEF3FA");
                p.SecondaryBtnHoverBg = Brush("#E1EAFB");
                p.SecondaryBtnPressedBg = Brush("#D3E0F6");
                p.SecondaryBtnBorder = Brush("#CFD9EA");
                p.ThemeCardActiveBg = GradBrush("#EEF4FF", 1.0, "#DCE8FF", 1.0, new Point(0, 0), new Point(0, 1));
                p.ThemeCardActiveBorder = Brush("#3B82F6");
                p.ThemeCardActiveFg = Brush("#2563EB");
                p.ThemeCardIdleBg = Brush("#F3F6FB");
                p.ThemeCardIdleBorder = Brush("#DCE3F0");
                p.InputBg = Brush("#FFFFFF");
                p.InputBorder = Brush("#CBD5E1");
                p.InputHoverBorder = Brush("#94A3B8");
                p.InputFocusBorder = Brush("#3B82F6");
            }
            return p;
        }

        public DropShadowEffect CreateShadow()
        {
            DropShadowEffect fx = new DropShadowEffect();
            fx.Color = ShadowColor;
            fx.Opacity = ShadowOpacity;
            fx.BlurRadius = ShadowBlur;
            fx.ShadowDepth = ShadowDepth;
            fx.Direction = 270;
            return fx;
        }

        public DropShadowEffect CreateBlueGlow(double opacity, double blurRadius)
        {
            if (!EnableGlow) return null;
            DropShadowEffect fx = new DropShadowEffect();
            fx.Color = GlowBlueColor;
            fx.Opacity = opacity;
            fx.BlurRadius = blurRadius;
            fx.ShadowDepth = 0;
            return fx;
        }
    }

    public static class VectorIcons
    {
        private static Line MkLine(double x1, double y1, double x2, double y2, double sw, Brush stroke)
        {
            Line l = new Line();
            l.X1 = x1;
            l.Y1 = y1;
            l.X2 = x2;
            l.Y2 = y2;
            l.Stroke = stroke;
            l.StrokeThickness = sw;
            l.StrokeStartLineCap = PenLineCap.Round;
            l.StrokeEndLineCap = PenLineCap.Round;
            return l;
        }

        private static Rectangle MkRect(double x, double y, double w, double h, double r, double sw, Brush stroke)
        {
            Rectangle rect = new Rectangle();
            rect.Width = w;
            rect.Height = h;
            rect.RadiusX = r;
            rect.RadiusY = r;
            rect.Stroke = stroke;
            rect.StrokeThickness = sw;
            Canvas.SetLeft(rect, x);
            Canvas.SetTop(rect, y);
            return rect;
        }

        private static Path MkVectorPath(string data, Brush stroke, Brush fill, double sw)
        {
            Path p = new Path();
            p.Data = Geometry.Parse(data);
            p.Stroke = stroke;
            p.Fill = fill;
            p.StrokeThickness = sw;
            p.StrokeStartLineCap = PenLineCap.Round;
            p.StrokeEndLineCap = PenLineCap.Round;
            p.StrokeLineJoin = PenLineJoin.Round;
            return p;
        }

        private static string BuildGearPathData(double cx, double cy, int teeth, double rOuter, double rRoot)
        {
            double step = (Math.PI * 2.0) / teeth;
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            double halfTip = step * 0.16;
            double halfBase = step * 0.27;
            System.Globalization.CultureInfo inv = System.Globalization.CultureInfo.InvariantCulture;

            for (int i = 0; i < teeth; i++)
            {
                double ang = -Math.PI / 2.0 + i * step;
                double a1 = ang - halfBase;
                double a2 = ang - halfTip;
                double a3 = ang + halfTip;
                double a4 = ang + halfBase;

                double x1 = cx + Math.Cos(a1) * rRoot;
                double y1 = cy + Math.Sin(a1) * rRoot;
                double x2 = cx + Math.Cos(a2) * rOuter;
                double y2 = cy + Math.Sin(a2) * rOuter;
                double x3 = cx + Math.Cos(a3) * rOuter;
                double y3 = cy + Math.Sin(a3) * rOuter;
                double x4 = cx + Math.Cos(a4) * rRoot;
                double y4 = cy + Math.Sin(a4) * rRoot;

                if (i == 0)
                    sb.AppendFormat(inv, "M {0:0.##},{1:0.##} ", x1, y1);
                else
                    sb.AppendFormat(inv, "A {0:0.##},{0:0.##} 0 0 1 {1:0.##},{2:0.##} ", rRoot, x1, y1);

                sb.AppendFormat(inv, "L {0:0.##},{1:0.##} ", x2, y2);
                sb.AppendFormat(inv, "A {0:0.##},{0:0.##} 0 0 1 {1:0.##},{2:0.##} ", rOuter, x3, y3);
                sb.AppendFormat(inv, "L {0:0.##},{1:0.##} ", x4, y4);
            }
            sb.Append("Z");
            return sb.ToString();
        }

        public static UIElement FoldIcon(bool expanded, Brush stroke)
        {
            return FoldIcon(expanded, false, stroke);
        }

        public static UIElement FoldIcon(bool expanded, bool dockRight, Brush stroke)
        {
            Viewbox vb = new Viewbox { Width = 20, Height = 20, Stretch = Stretch.Uniform };
            Canvas c = new Canvas { Width = 24, Height = 24 };
            c.Children.Add(MkVectorPath("M 5 3 H 19 A 2 2 0 0 1 21 5 V 19 A 2 2 0 0 1 19 21 H 5 A 2 2 0 0 1 3 19 V 5 A 2 2 0 0 1 5 3 Z", stroke, null, 1.65));
            c.Children.Add(MkVectorPath("M 9 3 V 21", stroke, null, 1.65));
            if (expanded)
                c.Children.Add(MkVectorPath("M 16 9 L 13 12 L 16 15", stroke, null, 1.65));
            else
                c.Children.Add(MkVectorPath("M 13.5 9 L 16.5 12 L 13.5 15", stroke, null, 1.65));
            if (dockRight)
                c.RenderTransform = new ScaleTransform(-1, 1, 12, 12);
            vb.Child = c;
            return vb;
        }

        public static UIElement PlusIcon(Brush stroke, double radius)
        {
            double s = radius * 2.0 + 4.0;
            double mid = s / 2.0;
            Canvas c = new Canvas { Width = s, Height = s };
            c.Children.Add(MkLine(mid - radius, mid, mid + radius, mid, 1.7, stroke));
            c.Children.Add(MkLine(mid, mid - radius, mid, mid + radius, 1.7, stroke));
            return c;
        }

        public static UIElement SplitIcon(UiPalette palette, bool active)
        {
            // Modern layered dual-window cards with titlebar dots/bars and center gap
            Canvas c = new Canvas { Width = 20, Height = 20 };

            Color accentCol = palette.Indicator.Color;
            Color fgCol = active ? accentCol : palette.RailIcon.Color;
            SolidColorBrush leftStroke = new SolidColorBrush(fgCol);
            leftStroke.Freeze();
            SolidColorBrush rightStroke = active
                ? leftStroke
                : new SolidColorBrush(Color.FromArgb(200, fgCol.R, fgCol.G, fgCol.B));
            rightStroke.Freeze();

            SolidColorBrush leftFill = active
                ? new SolidColorBrush(Color.FromArgb(95, accentCol.R, accentCol.G, accentCol.B))
                : new SolidColorBrush(Color.FromArgb(52, fgCol.R, fgCol.G, fgCol.B));
            leftFill.Freeze();

            SolidColorBrush rightFill = active
                ? new SolidColorBrush(Color.FromArgb(62, accentCol.R, accentCol.G, accentCol.B))
                : new SolidColorBrush(Color.FromArgb(24, fgCol.R, fgCol.G, fgCol.B));
            rightFill.Freeze();

            Rectangle leftCard = MkRect(1.5, 3.0, 7.6, 14.0, 2.2, 1.35, leftStroke);
            leftCard.Fill = leftFill;
            c.Children.Add(leftCard);

            // Tiny titlebar accent pill inside left window
            Rectangle leftBar = new Rectangle();
            leftBar.Width = 4.0;
            leftBar.Height = 1.6;
            leftBar.RadiusX = 0.8;
            leftBar.RadiusY = 0.8;
            leftBar.Fill = leftStroke;
            Canvas.SetLeft(leftBar, 3.3);
            Canvas.SetTop(leftBar, 5.4);
            c.Children.Add(leftBar);

            Rectangle rightCard = MkRect(10.9, 3.0, 7.6, 14.0, 2.2, 1.35, rightStroke);
            rightCard.Fill = rightFill;
            c.Children.Add(rightCard);

            // Tiny titlebar accent pill inside right window
            Rectangle rightBar = new Rectangle();
            rightBar.Width = 4.0;
            rightBar.Height = 1.6;
            rightBar.RadiusX = 0.8;
            rightBar.RadiusY = 0.8;
            rightBar.Fill = rightStroke;
            Canvas.SetLeft(rightBar, 12.7);
            Canvas.SetTop(rightBar, 5.4);
            c.Children.Add(rightBar);

            return c;
        }

        public static UIElement MaximizeIcon(bool isMax, UiPalette palette)
        {
            Color fgCol = isMax ? palette.Indicator.Color : palette.RailIcon.Color;
            SolidColorBrush stroke = new SolidColorBrush(fgCol);
            stroke.Freeze();

            Viewbox vb = new Viewbox { Width = 20, Height = 20, Stretch = Stretch.Uniform };
            Canvas c = new Canvas { Width = 24, Height = 24 };
            double sw = 1.75;
            if (!isMax)
            {
                c.Children.Add(MkVectorPath("M 8 3 H 5 A 2 2 0 0 0 3 5 V 8", stroke, null, sw));
                c.Children.Add(MkVectorPath("M 16 3 H 19 A 2 2 0 0 1 21 5 V 8", stroke, null, sw));
                c.Children.Add(MkVectorPath("M 3 16 V 19 A 2 2 0 0 0 5 21 H 8", stroke, null, sw));
                c.Children.Add(MkVectorPath("M 21 16 V 19 A 2 2 0 0 1 19 21 H 16", stroke, null, sw));
            }
            else
            {
                c.Children.Add(MkVectorPath("M 8 3 V 6 A 2 2 0 0 1 6 8 H 3", stroke, null, sw));
                c.Children.Add(MkVectorPath("M 16 3 V 6 A 2 2 0 0 0 18 8 H 21", stroke, null, sw));
                c.Children.Add(MkVectorPath("M 3 16 H 6 A 2 2 0 0 1 8 18 V 21", stroke, null, sw));
                c.Children.Add(MkVectorPath("M 21 16 H 18 A 2 2 0 0 0 16 18 V 21", stroke, null, sw));
            }
            vb.Child = c;
            return vb;
        }

        private static Path MkCornerPath(string data, Brush stroke, double sw)
        {
            return MkVectorPath(data, stroke, null, sw);
        }

        public static UIElement SettingsGearIcon(Brush stroke)
        {
            Viewbox vb = new Viewbox { Width = 20, Height = 20, Stretch = Stretch.Uniform };
            Canvas c = new Canvas { Width = 24, Height = 24 };
            c.Children.Add(MkVectorPath(BuildGearPathData(12.0, 12.0, 6, 9.6, 7.2), stroke, null, 1.65));
            c.Children.Add(MkVectorPath("M 15 12 A 3 3 0 1 1 9 12 A 3 3 0 1 1 15 12 Z", stroke, null, 1.65));
            vb.Child = c;
            return vb;
        }

        public static UIElement ThemeSystemIcon(Brush stroke)
        {
            Canvas c = new Canvas { Width = 20, Height = 20 };
            c.Children.Add(MkRect(3.0, 3.5, 14.0, 10.0, 1.8, 1.5, stroke));
            c.Children.Add(MkLine(7.0, 16.0, 13.0, 16.0, 1.5, stroke));
            c.Children.Add(MkLine(10.0, 13.5, 10.0, 16.0, 1.5, stroke));
            return c;
        }

        public static UIElement ThemeLightIcon(Brush stroke)
        {
            Canvas c = new Canvas { Width = 20, Height = 20 };
            Ellipse sun = new Ellipse { Width = 7.0, Height = 7.0, Stroke = stroke, StrokeThickness = 1.5 };
            Canvas.SetLeft(sun, 6.5);
            Canvas.SetTop(sun, 6.5);
            c.Children.Add(sun);
            for (int i = 0; i < 8; i++)
            {
                double rad = (i * 45.0) * Math.PI / 180.0;
                c.Children.Add(MkLine(
                    10.0 + Math.Cos(rad) * 5.6,
                    10.0 + Math.Sin(rad) * 5.6,
                    10.0 + Math.Cos(rad) * 7.8,
                    10.0 + Math.Sin(rad) * 7.8,
                    1.4,
                    stroke));
            }
            return c;
        }

        public static UIElement ThemeDarkIcon(Brush stroke)
        {
            Path path = new Path();
            path.Width = 20;
            path.Height = 20;
            path.Stroke = stroke;
            path.StrokeThickness = 1.5;
            path.StrokeLineJoin = PenLineJoin.Round;
            path.StrokeStartLineCap = PenLineCap.Round;
            path.StrokeEndLineCap = PenLineCap.Round;
            path.Data = Geometry.Parse("M 13.8 11.9 A 5.8 5.8 0 1 1 8.1 5.0 A 4.6 4.6 0 0 0 13.8 11.9 Z");
            return path;
        }

        public static UIElement CloseIcon(Brush stroke)
        {
            Canvas c = new Canvas { Width = 14, Height = 14 };
            c.Children.Add(MkLine(2.5, 2.5, 11.5, 11.5, 1.6, stroke));
            c.Children.Add(MkLine(11.5, 2.5, 2.5, 11.5, 1.6, stroke));
            return c;
        }

        public static UIElement SplitIconVertical(UiPalette palette, bool active)
        {
            Canvas c = new Canvas { Width = 20, Height = 20 };
            Color accentCol = palette.Indicator.Color;
            Color fgCol = active ? accentCol : palette.RailIcon.Color;
            SolidColorBrush stroke = new SolidColorBrush(fgCol);
            stroke.Freeze();
            SolidColorBrush fillTop = active
                ? new SolidColorBrush(Color.FromArgb(95, accentCol.R, accentCol.G, accentCol.B))
                : new SolidColorBrush(Color.FromArgb(52, fgCol.R, fgCol.G, fgCol.B));
            fillTop.Freeze();
            SolidColorBrush fillBot = active
                ? new SolidColorBrush(Color.FromArgb(62, accentCol.R, accentCol.G, accentCol.B))
                : new SolidColorBrush(Color.FromArgb(24, fgCol.R, fgCol.G, fgCol.B));
            fillBot.Freeze();

            Rectangle topCard = MkRect(2.5, 2.0, 15.0, 7.2, 2.0, 1.35, stroke);
            topCard.Fill = fillTop;
            c.Children.Add(topCard);
            Rectangle topBar = new Rectangle { Width = 4.6, Height = 1.5, RadiusX = 0.75, RadiusY = 0.75, Fill = stroke };
            Canvas.SetLeft(topBar, 4.6);
            Canvas.SetTop(topBar, 4.1);
            c.Children.Add(topBar);

            Rectangle botCard = MkRect(2.5, 10.8, 15.0, 7.2, 2.0, 1.35, stroke);
            botCard.Fill = fillBot;
            c.Children.Add(botCard);
            Rectangle botBar = new Rectangle { Width = 4.6, Height = 1.5, RadiusX = 0.75, RadiusY = 0.75, Fill = stroke };
            Canvas.SetLeft(botBar, 4.6);
            Canvas.SetTop(botBar, 12.9);
            c.Children.Add(botBar);
            return c;
        }

        public static UIElement MenuLaunchIcon(Brush stroke)
        {
            Canvas c = new Canvas { Width = 16, Height = 16 };
            c.Children.Add(MkRect(2.0, 3.0, 11.0, 11.0, 2.0, 1.4, stroke));
            c.Children.Add(MkLine(7.5, 8.5, 14.0, 2.0, 1.4, stroke));
            c.Children.Add(MkLine(10.0, 2.0, 14.0, 2.0, 1.4, stroke));
            c.Children.Add(MkLine(14.0, 2.0, 14.0, 6.0, 1.4, stroke));
            return c;
        }

        public static UIElement MenuDetachIcon(Brush stroke)
        {
            Canvas c = new Canvas { Width = 16, Height = 16 };
            c.Children.Add(MkRect(2.0, 3.0, 10.5, 10.0, 1.8, 1.4, stroke));
            c.Children.Add(MkLine(8.0, 8.0, 14.5, 8.0, 1.4, stroke));
            c.Children.Add(MkLine(12.2, 5.8, 14.5, 8.0, 1.4, stroke));
            c.Children.Add(MkLine(12.2, 10.2, 14.5, 8.0, 1.4, stroke));
            return c;
        }

        public static UIElement MenuWindowIcon(Brush stroke)
        {
            Canvas c = new Canvas { Width = 16, Height = 16 };
            c.Children.Add(MkRect(1.8, 2.5, 12.4, 11.0, 2.0, 1.4, stroke));
            c.Children.Add(MkLine(1.8, 5.8, 14.2, 5.8, 1.2, stroke));
            return c;
        }

        public static UIElement GeminiSparkleIcon(double size)
        {
            Viewbox vb = new Viewbox { Width = size, Height = size, Stretch = Stretch.Uniform };
            Canvas c = new Canvas { Width = 24, Height = 24 };
            System.Windows.Shapes.Path star = new System.Windows.Shapes.Path();
            star.Data = Geometry.Parse("M12,1.5 C12.5,7.4 16.6,11.5 22.5,12 C16.6,12.5 12.5,16.6 12,22.5 C11.5,16.6 7.4,12.5 1.5,12 C7.4,11.5 11.5,7.4 12,1.5 Z");
            LinearGradientBrush grad = new LinearGradientBrush(
                Color.FromRgb(0x4C, 0x8B, 0xF5),
                Color.FromRgb(0xB4, 0x7A, 0xFF),
                new Point(0, 0),
                new Point(1, 1));
            grad.Freeze();
            star.Fill = grad;
            c.Children.Add(star);
            vb.Child = c;
            return vb;
        }

        public static UIElement WebGlobeIcon(Brush stroke, double size)
        {
            Viewbox vb = new Viewbox { Width = size, Height = size, Stretch = Stretch.Uniform };
            Canvas c = new Canvas { Width = 24, Height = 24 };
            Ellipse outer = new Ellipse { Width = 18, Height = 18, Stroke = stroke, StrokeThickness = 1.8 };
            Canvas.SetLeft(outer, 3);
            Canvas.SetTop(outer, 3);
            c.Children.Add(outer);
            Ellipse meridian = new Ellipse { Width = 8.4, Height = 18, Stroke = stroke, StrokeThickness = 1.5 };
            Canvas.SetLeft(meridian, 7.8);
            Canvas.SetTop(meridian, 3);
            c.Children.Add(meridian);
            c.Children.Add(MkLine(3.2, 12.0, 20.8, 12.0, 1.5, stroke));
            vb.Child = c;
            return vb;
        }

        public static UIElement RestartIcon(Brush stroke, double size)
        {
            Viewbox vb = new Viewbox { Width = size, Height = size, Stretch = Stretch.Uniform };
            Canvas c = new Canvas { Width = 16, Height = 16 };
            Path arc = new Path();
            arc.Data = Geometry.Parse("M 13.0 8.0 A 5.0 5.0 0 1 1 11.4 4.2");
            arc.Stroke = stroke;
            arc.StrokeThickness = 1.55;
            arc.StrokeStartLineCap = PenLineCap.Round;
            arc.StrokeEndLineCap = PenLineCap.Round;
            c.Children.Add(arc);
            c.Children.Add(MkLine(11.4, 2.0, 11.4, 4.7, 1.5, stroke));
            c.Children.Add(MkLine(8.8, 4.5, 11.4, 4.7, 1.5, stroke));
            vb.Child = c;
            return vb;
        }

        public static UIElement PowerQuitIcon(Brush stroke, double size)
        {
            Viewbox vb = new Viewbox { Width = size, Height = size, Stretch = Stretch.Uniform };
            Canvas c = new Canvas { Width = 16, Height = 16 };
            Path arc = new Path();
            arc.Data = Geometry.Parse("M 5.0 4.4 A 4.8 4.8 0 1 0 11.0 4.4");
            arc.Stroke = stroke;
            arc.StrokeThickness = 1.55;
            arc.StrokeStartLineCap = PenLineCap.Round;
            arc.StrokeEndLineCap = PenLineCap.Round;
            c.Children.Add(arc);
            c.Children.Add(MkLine(8.0, 2.2, 8.0, 7.2, 1.6, stroke));
            vb.Child = c;
            return vb;
        }

        public static UIElement MoreDotsIcon(Brush stroke, double size)
        {
            Viewbox vb = new Viewbox { Width = size, Height = size, Stretch = Stretch.Uniform };
            Canvas c = new Canvas { Width = 16, Height = 16 };
            double[] xs = new double[] { 3.2, 8.0, 12.8 };
            for (int i = 0; i < xs.Length; i++)
            {
                Ellipse d = new Ellipse { Width = 2.4, Height = 2.4, Fill = stroke };
                Canvas.SetLeft(d, xs[i] - 1.2);
                Canvas.SetTop(d, 6.8);
                c.Children.Add(d);
            }
            vb.Child = c;
            return vb;
        }

        public static UIElement ArrowUpIcon(Brush stroke)
        {
            Canvas c = new Canvas { Width = 14, Height = 14 };
            c.Children.Add(MkLine(3.2, 8.8, 7.0, 5.0, 1.6, stroke));
            c.Children.Add(MkLine(7.0, 5.0, 10.8, 8.8, 1.6, stroke));
            return c;
        }

        public static UIElement ArrowDownIcon(Brush stroke)
        {
            Canvas c = new Canvas { Width = 14, Height = 14 };
            c.Children.Add(MkLine(3.2, 5.2, 7.0, 9.0, 1.6, stroke));
            c.Children.Add(MkLine(7.0, 9.0, 10.8, 5.2, 1.6, stroke));
            return c;
        }

        public static UIElement ExternalOpenIcon(Brush stroke)
        {
            Canvas c = new Canvas { Width = 16, Height = 16 };
            c.Children.Add(MkCornerPath("M 9.2 3.0 L 13.0 3.0 L 13.0 6.8", stroke, 1.45));
            c.Children.Add(MkLine(13.0, 3.0, 7.2, 8.8, 1.45, stroke));
            c.Children.Add(MkCornerPath("M 6.8 3.6 L 3.8 3.6 Q 2.6 3.6 2.6 4.8 L 2.6 12.2 Q 2.6 13.4 3.8 13.4 L 11.2 13.4 Q 12.4 13.4 12.4 12.2 L 12.4 9.2", stroke, 1.35));
            return c;
        }

        public static UIElement DevToolsIcon(Brush stroke)
        {
            Canvas c = new Canvas { Width = 16, Height = 16 };
            c.Children.Add(MkLine(5.6, 4.6, 2.4, 8.0, 1.45, stroke));
            c.Children.Add(MkLine(2.4, 8.0, 5.6, 11.4, 1.45, stroke));
            c.Children.Add(MkLine(10.4, 4.6, 13.6, 8.0, 1.45, stroke));
            c.Children.Add(MkLine(13.6, 8.0, 10.4, 11.4, 1.45, stroke));
            c.Children.Add(MkLine(9.0, 3.6, 7.0, 12.4, 1.35, stroke));
            return c;
        }

        public static UIElement MuteIcon(Brush stroke, double size)
        {
            Canvas c = new Canvas { Width = size, Height = size };
            double s = size / 16.0;
            c.Children.Add(MkLine(2.5 * s, 6 * s, 5.5 * s, 6 * s, 1.4, stroke));
            c.Children.Add(MkLine(5.5 * s, 6 * s, 9 * s, 3 * s, 1.4, stroke));
            c.Children.Add(MkLine(9 * s, 3 * s, 9 * s, 13 * s, 1.4, stroke));
            c.Children.Add(MkLine(9 * s, 13 * s, 5.5 * s, 10 * s, 1.4, stroke));
            c.Children.Add(MkLine(5.5 * s, 10 * s, 2.5 * s, 10 * s, 1.4, stroke));
            c.Children.Add(MkLine(2.5 * s, 6 * s, 2.5 * s, 10 * s, 1.4, stroke));
            c.Children.Add(MkLine(11 * s, 5.5 * s, 14.5 * s, 10.5 * s, 1.4, stroke));
            c.Children.Add(MkLine(14.5 * s, 5.5 * s, 11 * s, 10.5 * s, 1.4, stroke));
            return c;
        }

        public static UIElement VolumeIcon(Brush stroke, double size)
        {
            Canvas c = new Canvas { Width = size, Height = size };
            double s = size / 16.0;
            c.Children.Add(MkLine(2.5 * s, 6 * s, 5.5 * s, 6 * s, 1.4, stroke));
            c.Children.Add(MkLine(5.5 * s, 6 * s, 9 * s, 3 * s, 1.4, stroke));
            c.Children.Add(MkLine(9 * s, 3 * s, 9 * s, 13 * s, 1.4, stroke));
            c.Children.Add(MkLine(9 * s, 13 * s, 5.5 * s, 10 * s, 1.4, stroke));
            c.Children.Add(MkLine(5.5 * s, 10 * s, 2.5 * s, 10 * s, 1.4, stroke));
            c.Children.Add(MkLine(2.5 * s, 6 * s, 2.5 * s, 10 * s, 1.4, stroke));
            c.Children.Add(MkLine(11.5 * s, 5.5 * s, 11.5 * s, 10.5 * s, 1.4, stroke));
            c.Children.Add(MkLine(13.8 * s, 3.8 * s, 13.8 * s, 12.2 * s, 1.4, stroke));
            return c;
        }

        public static UIElement MoonIcon(Brush stroke, double size)
        {
            Canvas c = new Canvas { Width = size, Height = size };
            Path p = new Path();
            p.Data = Geometry.Parse("M 11.5,9.5 A 4.8,4.8 0 1 1 6.5,3.5 A 3.8,3.8 0 0 0 11.5,9.5 Z");
            p.Stroke = stroke;
            p.StrokeThickness = 1.4;
            p.Stretch = Stretch.Uniform;
            p.Width = size - 2;
            p.Height = size - 2;
            Canvas.SetLeft(p, 1);
            Canvas.SetTop(p, 1);
            c.Children.Add(p);
            return c;
        }

        public static UIElement BellIcon(bool muted, Brush stroke, double size)
        {
            Viewbox vb = new Viewbox { Width = size, Height = size, Stretch = Stretch.Uniform };
            Canvas c = new Canvas { Width = 24, Height = 24 };
            double sw = 1.75;
            c.Children.Add(MkVectorPath("M 18 8 A 6 6 0 0 0 6 8 C 6 15 3 17 3 17 H 21 C 21 17 18 15 18 8 Z", stroke, null, sw));
            c.Children.Add(MkVectorPath("M 13.73 21 A 2 2 0 0 1 10.27 21", stroke, null, sw));
            if (muted)
            {
                c.Children.Add(MkLine(3.2, 3.2, 20.8, 20.8, 1.9, stroke));
            }
            vb.Child = c;
            return vb;
        }

        public static UIElement MinimizeIcon(Brush stroke, double size)
        {
            Viewbox vb = new Viewbox { Width = size, Height = size, Stretch = Stretch.Uniform };
            Canvas c = new Canvas { Width = 24, Height = 24 };
            c.Children.Add(MkLine(5, 12, 19, 12, 2.0, stroke));
            vb.Child = c;
            return vb;
        }

        public static UIElement DownloadDoneIcon(Brush stroke, double size)
        {
            Viewbox vb = new Viewbox { Width = size, Height = size, Stretch = Stretch.Uniform };
            Canvas c = new Canvas { Width = 24, Height = 24 };
            double sw = 1.8;
            c.Children.Add(MkVectorPath("M 12 3 V 15", stroke, null, sw));
            c.Children.Add(MkVectorPath("M 7 10 L 12 15 L 17 10", stroke, null, sw));
            c.Children.Add(MkVectorPath("M 4 17 V 19 A 2 2 0 0 0 6 21 H 18 A 2 2 0 0 0 20 19 V 17", stroke, null, sw));
            vb.Child = c;
            return vb;
        }

        public static UIElement ErrorAlertIcon(Brush stroke, double size)
        {
            Viewbox vb = new Viewbox { Width = size, Height = size, Stretch = Stretch.Uniform };
            Canvas c = new Canvas { Width = 24, Height = 24 };
            double sw = 1.8;
            c.Children.Add(MkVectorPath("M 10.29 3.86 L 1.82 18 A 2 2 0 0 0 3.53 21 H 20.47 A 2 2 0 0 0 22.18 18 L 13.71 3.86 A 2 2 0 0 0 10.29 3.86 Z", stroke, null, sw));
            c.Children.Add(MkLine(12, 9, 12, 13.2, 1.9, stroke));
            Ellipse dot = new Ellipse { Width = 2.2, Height = 2.2, Fill = stroke };
            Canvas.SetLeft(dot, 10.9);
            Canvas.SetTop(dot, 15.8);
            c.Children.Add(dot);
            vb.Child = c;
            return vb;
        }

        public static UIElement AiSparkIcon(Brush stroke, double size)
        {
            Viewbox vb = new Viewbox { Width = size, Height = size, Stretch = Stretch.Uniform };
            Canvas c = new Canvas { Width = 24, Height = 24 };
            c.Children.Add(MkVectorPath("M 12 3 L 14.3 9.7 L 21 12 L 14.3 14.3 L 12 21 L 9.7 14.3 L 3 12 L 9.7 9.7 Z", stroke, null, 1.7));
            vb.Child = c;
            return vb;
        }

        public static UIElement UpdateArrowIcon(Brush stroke, double size)
        {
            Canvas c = new Canvas { Width = size, Height = size };
            double s = size / 16.0;
            c.Children.Add(MkLine(8 * s, 13 * s, 8 * s, 3.5 * s, 1.45, stroke));
            c.Children.Add(MkLine(4.5 * s, 7 * s, 8 * s, 3.5 * s, 1.45, stroke));
            c.Children.Add(MkLine(11.5 * s, 7 * s, 8 * s, 3.5 * s, 1.45, stroke));
            return c;
        }

        public static UIElement SplitLeftIcon(Brush stroke, double size)
        {
            Viewbox vb = new Viewbox { Width = size, Height = size, Stretch = Stretch.Uniform };
            Canvas c = new Canvas { Width = 24, Height = 24 };
            c.Children.Add(MkVectorPath("M 4.5 7.5 A 1 1 0 0 1 5.5 6.5 H 10.5 V 17.5 H 5.5 A 1 1 0 0 1 4.5 16.5 Z", null, stroke, 0));
            c.Children.Add(MkVectorPath("M 4 5 H 20 A 2 2 0 0 1 22 7 V 17 A 2 2 0 0 1 20 19 H 4 A 2 2 0 0 1 2 17 V 7 A 2 2 0 0 1 4 5 Z", stroke, null, 1.75));
            c.Children.Add(MkVectorPath("M 12 5 V 19", stroke, null, 1.65));
            vb.Child = c;
            return vb;
        }

        public static UIElement SplitRightIcon(Brush stroke, double size)
        {
            Viewbox vb = new Viewbox { Width = size, Height = size, Stretch = Stretch.Uniform };
            Canvas c = new Canvas { Width = 24, Height = 24 };
            c.Children.Add(MkVectorPath("M 13.5 6.5 H 18.5 A 1 1 0 0 1 19.5 7.5 V 16.5 A 1 1 0 0 1 18.5 17.5 H 13.5 Z", null, stroke, 0));
            c.Children.Add(MkVectorPath("M 4 5 H 20 A 2 2 0 0 1 22 7 V 17 A 2 2 0 0 1 20 19 H 4 A 2 2 0 0 1 2 17 V 7 A 2 2 0 0 1 4 5 Z", stroke, null, 1.75));
            c.Children.Add(MkVectorPath("M 12 5 V 19", stroke, null, 1.65));
            vb.Child = c;
            return vb;
        }

        public static UIElement SwapHorizontalIcon(Brush stroke, double size)
        {
            Viewbox vb = new Viewbox { Width = size, Height = size, Stretch = Stretch.Uniform };
            Canvas c = new Canvas { Width = 24, Height = 24 };
            c.Children.Add(MkVectorPath("M 4 8 H 20 M 16 4 L 20 8 L 16 12", stroke, null, 1.85));
            c.Children.Add(MkVectorPath("M 20 16 H 4 M 8 12 L 4 16 L 8 20", stroke, null, 1.85));
            vb.Child = c;
            return vb;
        }

        public static UIElement DrawerIcon(Brush stroke, double size)
        {
            Viewbox vb = new Viewbox { Width = size, Height = size, Stretch = Stretch.Uniform };
            Canvas c = new Canvas { Width = 24, Height = 24 };
            c.Children.Add(MkVectorPath("M 5.45 5.11 L 2 12 V 18 A 2 2 0 0 0 4 20 H 20 A 2 2 0 0 0 22 18 V 12 L 18.55 5.11 A 2 2 0 0 0 16.76 4 H 7.24 A 2 2 0 0 0 5.45 5.11 Z", stroke, null, 1.65));
            c.Children.Add(MkVectorPath("M 2 12 H 7.5 A 1 1 0 0 1 8.4 12.55 L 9.1 13.95 A 2 2 0 0 0 10.89 15 H 13.11 A 2 2 0 0 0 14.9 13.95 L 15.6 12.55 A 1 1 0 0 1 16.5 12 H 22", stroke, null, 1.65));
            vb.Child = c;
            return vb;
        }

        public static UIElement ArchiveIcon(Brush stroke, double size)
        {
            Canvas c = new Canvas { Width = size, Height = size };
            double s = size / 16.0;
            Rectangle top = new Rectangle { Width = 12 * s, Height = 3 * s, RadiusX = 1, RadiusY = 1, Stroke = stroke, StrokeThickness = 1.3 };
            Canvas.SetLeft(top, 2 * s);
            Canvas.SetTop(top, 2.5 * s);
            c.Children.Add(top);
            Rectangle body = new Rectangle { Width = 10 * s, Height = 8 * s, RadiusX = 1, RadiusY = 1, Stroke = stroke, StrokeThickness = 1.3 };
            Canvas.SetLeft(body, 3 * s);
            Canvas.SetTop(body, 5.5 * s);
            c.Children.Add(body);
            c.Children.Add(MkLine(6.2 * s, 8.8 * s, 9.8 * s, 8.8 * s, 1.3, stroke));
            return c;
        }

        public static UIElement MailSendIcon(Brush stroke, double size)
        {
            Canvas c = new Canvas { Width = size, Height = size };
            double s = size / 16.0;
            Path p = new Path
            {
                Stroke = stroke,
                StrokeThickness = 1.3,
                StrokeLineJoin = PenLineJoin.Round,
                Data = Geometry.Parse(string.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    "M {0:0.##},{1:0.##} L {2:0.##},{3:0.##} L {4:0.##},{5:0.##} L {6:0.##},{7:0.##} Z M {8:0.##},{9:0.##} L {10:0.##},{11:0.##}",
                    2 * s, 8 * s,
                    14 * s, 2.5 * s,
                    10.2 * s, 13.8 * s,
                    7.2 * s, 9.4 * s,
                    14 * s, 2.5 * s,
                    7.2 * s, 9.4 * s))
            };
            c.Children.Add(p);
            return c;
        }

        public static UIElement EyeOffIcon(Brush stroke, double size)
        {
            Canvas c = new Canvas { Width = size, Height = size };
            double s = size / 16.0;
            Path p = new Path
            {
                Stroke = stroke,
                StrokeThickness = 1.3,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Data = Geometry.Parse(string.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    "M {0:0.##},{1:0.##} Q {2:0.##},{3:0.##} {4:0.##},{5:0.##} M {6:0.##},{7:0.##} Q {8:0.##},{9:0.##} {10:0.##},{11:0.##}",
                    2 * s, 8 * s,
                    8 * s, 3 * s,
                    14 * s, 8 * s,
                    2 * s, 8 * s,
                    8 * s, 13 * s,
                    14 * s, 8 * s))
            };
            c.Children.Add(p);
            c.Children.Add(MkLine(2.8 * s, 13.2 * s, 13.2 * s, 2.8 * s, 1.35, stroke));
            return c;
        }

        public static UIElement RestoreSidebarIcon(Brush stroke, double size)
        {
            Canvas c = new Canvas { Width = size, Height = size };
            double s = size / 16.0;
            c.Children.Add(MkLine(3 * s, 8 * s, 12.5 * s, 8 * s, 1.4, stroke));
            c.Children.Add(MkLine(8.5 * s, 4.5 * s, 12.5 * s, 8 * s, 1.4, stroke));
            c.Children.Add(MkLine(8.5 * s, 11.5 * s, 12.5 * s, 8 * s, 1.4, stroke));
            c.Children.Add(MkLine(3 * s, 3 * s, 3 * s, 13 * s, 1.4, stroke));
            return c;
        }
    }

    public class ChatSwitch : Border
    {
        private readonly Border _track;
        private readonly Ellipse _knob;
        private readonly TranslateTransform _knobShift;
        private readonly GradientStop _trackStop0;
        private readonly GradientStop _trackStop1;
        private readonly SolidColorBrush _trackBorderBrush;
        private readonly RadialGradientBrush _darkOffKnob;
        private readonly RadialGradientBrush _lightOffKnob;
        private readonly RadialGradientBrush _onKnob;
        private readonly SolidColorBrush _fallbackKnobStroke;
        private readonly DropShadowEffect _knobShadow;
        private UiPalette _palette;
        private bool _isOn;
        private bool _isHovered;

        public event Action<bool> Toggled;

        public bool IsOn
        {
            get { return _isOn; }
            set
            {
                if (_isOn == value) return;
                _isOn = value;
                UpdateVisual(true);
            }
        }

        public ChatSwitch(bool initial, UiPalette palette)
        {
            _isOn = initial;
            _palette = palette;
            Width = 42;
            Height = 24;
            Cursor = Cursors.Hand;
            Background = Brushes.Transparent;

            _trackStop0 = new GradientStop(Color.FromRgb(0x23, 0x25, 0x2C), 0.0);
            _trackStop1 = new GradientStop(Color.FromRgb(0x2A, 0x2D, 0x36), 1.0);
            LinearGradientBrush trackBg = new LinearGradientBrush();
            trackBg.StartPoint = new Point(0, 0);
            trackBg.EndPoint = new Point(1, 0.5);
            trackBg.GradientStops.Add(_trackStop0);
            trackBg.GradientStops.Add(_trackStop1);

            _trackBorderBrush = new SolidColorBrush(Color.FromRgb(0x3E, 0x42, 0x4E));

            _darkOffKnob = new RadialGradientBrush();
            _darkOffKnob.GradientOrigin = new Point(0.35, 0.28);
            _darkOffKnob.Center = new Point(0.45, 0.45);
            _darkOffKnob.RadiusX = 0.65;
            _darkOffKnob.RadiusY = 0.65;
            _darkOffKnob.GradientStops.Add(new GradientStop(Color.FromRgb(0xE5, 0xE7, 0xEB), 0.0));
            _darkOffKnob.GradientStops.Add(new GradientStop(Color.FromRgb(0x8E, 0x95, 0xA5), 1.0));
            _darkOffKnob.Freeze();

            _lightOffKnob = new RadialGradientBrush();
            _lightOffKnob.GradientOrigin = new Point(0.35, 0.28);
            _lightOffKnob.Center = new Point(0.45, 0.45);
            _lightOffKnob.RadiusX = 0.65;
            _lightOffKnob.RadiusY = 0.65;
            _lightOffKnob.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xFF, 0xFF), 0.0));
            _lightOffKnob.GradientStops.Add(new GradientStop(Color.FromRgb(0xE2, 0xE8, 0xF0), 1.0));
            _lightOffKnob.Freeze();

            _onKnob = new RadialGradientBrush();
            _onKnob.GradientOrigin = new Point(0.35, 0.28);
            _onKnob.Center = new Point(0.45, 0.45);
            _onKnob.RadiusX = 0.65;
            _onKnob.RadiusY = 0.65;
            _onKnob.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xFF, 0xFF), 0.0));
            _onKnob.GradientStops.Add(new GradientStop(Color.FromRgb(0xE8, 0xEF, 0xFA), 1.0));
            _onKnob.Freeze();

            _fallbackKnobStroke = new SolidColorBrush(Color.FromArgb(0x33, 0x00, 0x00, 0x00));
            _fallbackKnobStroke.Freeze();

            _knobShadow = new DropShadowEffect();
            _knobShadow.Color = Color.FromRgb(0, 0, 0);
            _knobShadow.Opacity = 0.35;
            _knobShadow.BlurRadius = 3;
            _knobShadow.ShadowDepth = 1.5;
            _knobShadow.Direction = 270;

            _track = new Border();
            _track.Width = 42;
            _track.Height = 24;
            _track.CornerRadius = new CornerRadius(12);
            _track.BorderThickness = new Thickness(1);
            _track.Background = trackBg;
            _track.BorderBrush = _trackBorderBrush;

            _knob = new Ellipse();
            _knob.Width = 18;
            _knob.Height = 18;
            _knob.HorizontalAlignment = HorizontalAlignment.Left;
            _knob.VerticalAlignment = VerticalAlignment.Center;
            _knob.Margin = new Thickness(2, 0, 0, 0);
            _knobShift = new TranslateTransform(_isOn ? 18 : 0, 0);
            _knob.RenderTransform = _knobShift;

            _track.Child = _knob;
            Child = _track;

            MouseEnter += delegate(object s, MouseEventArgs e)
            {
                _isHovered = true;
                UpdateVisual(true);
            };
            MouseLeave += delegate(object s, MouseEventArgs e)
            {
                _isHovered = false;
                UpdateVisual(true);
            };
            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (!IsEnabled) return;
                _isOn = !_isOn;
                UpdateVisual(true);
                Action<bool> h = Toggled;
                if (h != null) h(_isOn);
                e.Handled = true;
            };

            UpdateVisual(false);
        }

        public void ApplyPalette(UiPalette palette)
        {
            _palette = palette;
            UpdateVisual(false);
        }

        private void UpdateVisual(bool animate)
        {
            bool dark = _palette == null || _palette.IsDark;
            bool glow = _palette == null || _palette.EnableGlow;

            Color c0;
            Color c1;
            Color cb;
            if (_isOn)
            {
                if (dark)
                {
                    c0 = Color.FromRgb(0x3B, 0x82, 0xF6);
                    c1 = Color.FromRgb(0x6B, 0x9B, 0xF8);
                    cb = glow
                        ? Color.FromArgb(0x7A, 0x93, 0xC5, 0xFD)
                        : Color.FromRgb(0x60, 0xA5, 0xFA);
                }
                else
                {
                    c0 = Color.FromRgb(0x25, 0x63, 0xEB);
                    c1 = Color.FromRgb(0x55, 0x88, 0xFA);
                    cb = Color.FromRgb(0x7A, 0xA8, 0xFF);
                }
            }
            else
            {
                if (dark)
                {
                    c0 = Color.FromRgb(0x23, 0x25, 0x2C);
                    c1 = Color.FromRgb(0x2A, 0x2D, 0x36);
                    cb = _isHovered
                        ? Color.FromRgb(0x58, 0x60, 0x74)
                        : Color.FromRgb(0x3E, 0x42, 0x4E);
                }
                else
                {
                    c0 = Color.FromRgb(0xCB, 0xD5, 0xE1);
                    c1 = Color.FromRgb(0xDC, 0xE3, 0xF0);
                    cb = _isHovered
                        ? Color.FromRgb(0x88, 0x9A, 0xB5)
                        : Color.FromRgb(0xB0, 0xBD, 0xD0);
                }
            }

            _knob.Fill = _isOn ? _onKnob : (dark ? _darkOffKnob : _lightOffKnob);
            if (glow)
            {
                _knob.Stroke = Brushes.Transparent;
                _knob.StrokeThickness = 0;
                _knob.Effect = _knobShadow;
            }
            else
            {
                _knob.Stroke = _fallbackKnobStroke;
                _knob.StrokeThickness = 0.6;
                _knob.Effect = null;
            }

            if (_isOn && glow)
            {
                DropShadowEffect fx = new DropShadowEffect();
                fx.Color = Color.FromRgb(0x3B, 0x82, 0xF6);
                fx.Opacity = dark ? 0.40 : 0.28;
                fx.BlurRadius = dark ? 9 : 8;
                fx.ShadowDepth = 0;
                _track.Effect = fx;
            }
            else
            {
                _track.Effect = null;
            }

            double targetX = _isOn ? 18.0 : 0.0;
            if (animate)
            {
                Duration dur = TimeSpan.FromMilliseconds(165);
                CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };

                DoubleAnimation xAnim = new DoubleAnimation(targetX, dur);
                xAnim.EasingFunction = ease;
                _knobShift.BeginAnimation(TranslateTransform.XProperty, xAnim);

                ColorAnimation a0 = new ColorAnimation(c0, dur);
                a0.EasingFunction = ease;
                _trackStop0.BeginAnimation(GradientStop.ColorProperty, a0);

                ColorAnimation a1 = new ColorAnimation(c1, dur);
                a1.EasingFunction = ease;
                _trackStop1.BeginAnimation(GradientStop.ColorProperty, a1);

                ColorAnimation ab = new ColorAnimation(cb, dur);
                ab.EasingFunction = ease;
                _trackBorderBrush.BeginAnimation(SolidColorBrush.ColorProperty, ab);
            }
            else
            {
                _knobShift.BeginAnimation(TranslateTransform.XProperty, null);
                _knobShift.X = targetX;
                _trackStop0.BeginAnimation(GradientStop.ColorProperty, null);
                _trackStop0.Color = c0;
                _trackStop1.BeginAnimation(GradientStop.ColorProperty, null);
                _trackStop1.Color = c1;
                _trackBorderBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
                _trackBorderBrush.Color = cb;
            }
        }
    }

    public static class UiFactory
    {
        public static ControlTemplate PillButtonTemplate(double radius, Brush hoverBg)
        {
            return PillButtonTemplate(radius, hoverBg, null, null, false);
        }

        public static ControlTemplate PillButtonTemplate(double radius, Brush hoverBg, Brush pressedBg, Brush hoverBorder, bool pressScale)
        {
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            bd.SetValue(UIElement.RenderTransformOriginProperty, new Point(0.5, 0.5));
            bd.SetValue(UIElement.RenderTransformProperty, new ScaleTransform(1.0, 1.0));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetBinding(ContentPresenter.HorizontalAlignmentProperty, new System.Windows.Data.Binding("HorizontalContentAlignment") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            cp.SetBinding(ContentPresenter.VerticalAlignmentProperty, new System.Windows.Data.Binding("VerticalContentAlignment") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.AppendChild(cp);

            tpl.VisualTree = bd;

            if (hoverBg != null || hoverBorder != null)
            {
                Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
                if (hoverBg != null)
                    hover.Setters.Add(new Setter(Border.BackgroundProperty, hoverBg, "bd"));
                if (hoverBorder != null)
                    hover.Setters.Add(new Setter(Border.BorderBrushProperty, hoverBorder, "bd"));
                tpl.Triggers.Add(hover);
            }

            if (pressedBg != null || pressScale)
            {
                Trigger pressed = new Trigger { Property = System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty, Value = true };
                if (pressedBg != null)
                    pressed.Setters.Add(new Setter(Border.BackgroundProperty, pressedBg, "bd"));
                if (pressScale)
                {
                    ScaleTransform st = new ScaleTransform(0.97, 0.97);
                    st.Freeze();
                    pressed.Setters.Add(new Setter(UIElement.RenderTransformProperty, st, "bd"));
                }
                tpl.Triggers.Add(pressed);
            }

            Trigger disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45, "bd"));
            tpl.Triggers.Add(disabled);

            return tpl;
        }

        public static Button PillButton(string text, UiPalette p, bool primary, bool dangerText)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.FontFamily = UiFonts.Primary;
            btn.FontSize = 15;
            btn.FontWeight = FontWeights.Medium;
            btn.Padding = new Thickness(16, 0, 16, 0);
            btn.HorizontalContentAlignment = HorizontalAlignment.Center;
            btn.VerticalContentAlignment = VerticalAlignment.Center;
            btn.Height = 38;
            btn.Cursor = Cursors.Hand;

            if (primary)
            {
                btn.Background = p.PrimaryBtnBg;
                btn.Foreground = p.PrimaryBtnFg;
                btn.BorderBrush = p.PrimaryBtnBorder;
                btn.BorderThickness = new Thickness(1);
                btn.Template = PillButtonTemplate(19, p.PrimaryBtnHoverBg, p.PrimaryBtnPressedBg, null, true);
                if (p.EnableGlow)
                {
                    btn.Effect = p.CreateBlueGlow(p.IsDark ? 0.38 : 0.25, 10);
                }
            }
            else if (dangerText)
            {
                btn.Background = Brushes.Transparent;
                btn.Foreground = p.Danger;
                btn.BorderThickness = new Thickness(0);
                btn.Template = PillButtonTemplate(19, p.Hover, null, null, true);
            }
            else
            {
                btn.Background = p.SecondaryBtnBg;
                btn.Foreground = p.Ink;
                btn.BorderBrush = p.SecondaryBtnBorder;
                btn.BorderThickness = new Thickness(1);
                btn.Template = PillButtonTemplate(19, p.SecondaryBtnHoverBg, p.SecondaryBtnPressedBg, p.InputHoverBorder, true);
            }
            return btn;
        }

        public static Button LinkPillButton(string text, UiPalette p)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.FontFamily = UiFonts.Primary;
            btn.FontSize = 14.8;
            btn.FontWeight = FontWeights.Medium;
            btn.Padding = new Thickness(12, 0, 12, 0);
            btn.HorizontalContentAlignment = HorizontalAlignment.Center;
            btn.VerticalContentAlignment = VerticalAlignment.Center;
            btn.Height = 34;
            btn.Cursor = Cursors.Hand;
            btn.BorderThickness = new Thickness(0);
            btn.Background = Brushes.Transparent;
            btn.Foreground = p.Accent;
            btn.Template = PillButtonTemplate(16, p.Hover, null, null, true);
            return btn;
        }

        public static Button CloseCircleButton(UiPalette p, Action onClick)
        {
            Button btn = new Button();
            btn.Width = 32;
            btn.Height = 32;
            btn.Background = Brushes.Transparent;
            btn.BorderThickness = new Thickness(0);
            btn.Cursor = Cursors.Hand;
            btn.Content = VectorIcons.CloseIcon(p.Minor);
            btn.Template = PillButtonTemplate(16, p.Hover, null, null, true);
            btn.Click += delegate(object s, RoutedEventArgs e)
            {
                if (onClick != null) onClick();
            };
            return btn;
        }
    }

    public static class DialogStyles
    {
        private const string MarkerKey = "__GravityCoreDialogStylesDict__";

        public static void ApplyTo(FrameworkElement host, UiPalette p)
        {
            if (host == null || p == null) return;
            try
            {
                ResourceDictionary dict = BuildDictionary(p);
                dict[MarkerKey] = true;

                ResourceDictionary target = host.Resources;
                if (target == null)
                {
                    target = new ResourceDictionary();
                    host.Resources = target;
                }
                for (int i = target.MergedDictionaries.Count - 1; i >= 0; i--)
                {
                    ResourceDictionary md = target.MergedDictionaries[i];
                    if (md != null && md.Contains(MarkerKey))
                    {
                        target.MergedDictionaries.RemoveAt(i);
                    }
                }
                target.MergedDictionaries.Add(dict);
            }
            catch (Exception ex)
            {
                Logger.Error("DialogStyles.ApplyTo failed", ex);
            }
        }

        private static ResourceDictionary BuildDictionary(UiPalette p)
        {
            bool dark = p.IsDark;
            bool glow = p.EnableGlow;

            string sbTrackHover = dark ? "#14FFFFFF" : "#121C2B4E";
            string sbThumb = dark ? "#4A5060" : "#B8C4D8";
            string sbThumbHover = dark ? "#646D82" : "#8EA0BD";
            string sbThumbDrag = dark ? "#7F8AA3" : "#697FA3";

            string inputBg = dark ? "#1E2028" : "#FFFFFF";
            string inputBorder = dark ? "#3E424E" : "#CBD5E1";
            string inputHoverBorder = dark ? "#555B6E" : "#94A3B8";
            string inputFocusBorder = dark ? "#5B8AF7" : "#3B82F6";
            string inputFg = dark ? "#E5E7EB" : "#1C2B4E";
            string caretColor = dark ? "#60A5FA" : "#315ECA";
            string selColor = dark ? "#4F7EF7" : "#3B82F6";

            string arrowIdle = dark ? "#9CA3AF" : "#64748B";
            string arrowHover = dark ? "#E5E7EB" : "#1E293B";
            string arrowOpen = dark ? "#60A5FA" : "#2563EB";

            string popupBg = dark ? "#23252C" : "#FFFFFF";
            string popupBorder = dark ? "#3E424E" : "#CBD5E1";
            string popupEffectXml = glow
                ? (dark
                    ? "<Border.Effect><DropShadowEffect Color=\"#000000\" Opacity=\"0.48\" BlurRadius=\"14\" ShadowDepth=\"4\" Direction=\"270\"/></Border.Effect>"
                    : "<Border.Effect><DropShadowEffect Color=\"#1E3A8A\" Opacity=\"0.16\" BlurRadius=\"14\" ShadowDepth=\"4\" Direction=\"270\"/></Border.Effect>")
                : string.Empty;

            string itemHover = dark ? "#2E3B5E" : "#EBF2FF";
            string itemSelected = dark ? "#3B82F6" : "#3B82F6";
            string itemSelectedFg = "#FFFFFF";

            string cbIdleBg = dark ? "#23252C" : "#F4F7FC";
            string cbIdleBorder = dark ? "#4A5060" : "#94A3B8";
            string cbHoverBorder = dark ? "#6B7590" : "#3B82F6";
            string cbCheckStart = dark ? "#4F7EF7" : "#315ECA";
            string cbCheckEnd = dark ? "#60A5FA" : "#4F7EF7";
            string cbCheckBorder = dark ? "#60A5FA" : "#3B82F6";

            string slTrackBg = dark ? "#2A2D36" : "#DCE3F0";
            string slFillStart = dark ? "#3B82F6" : "#315ECA";
            string slFillEnd = dark ? "#60A5FA" : "#4F7EF7";
            string slThumbBg = dark ? "#F3F6FB" : "#FFFFFF";
            string slThumbBorder = dark ? "#60A5FA" : "#3B82F6";
            string slThumbHoverBorder = dark ? "#93C5FD" : "#2563EB";

            string xaml = @"<ResourceDictionary xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"">

  <Style TargetType=""{x:Type ScrollBar}"">
    <Setter Property=""SnapsToDevicePixels"" Value=""True""/>
    <Setter Property=""OverridesDefaultStyle"" Value=""True""/>
    <Setter Property=""Background"" Value=""Transparent""/>
    <Style.Triggers>
      <Trigger Property=""Orientation"" Value=""Vertical"">
        <Setter Property=""Width"" Value=""10""/>
        <Setter Property=""Height"" Value=""Auto""/>
        <Setter Property=""Template"">
          <Setter.Value>
            <ControlTemplate TargetType=""{x:Type ScrollBar}"">
              <Grid Background=""Transparent"" Width=""10"">
                <Border x:Name=""trackBg"" Background=""Transparent"" CornerRadius=""4"" Margin=""1,2""/>
                <Track x:Name=""PART_Track"" IsDirectionReversed=""True"">
                  <Track.DecreaseRepeatButton>
                    <RepeatButton Command=""ScrollBar.PageUpCommand"" Focusable=""False"" IsTabStop=""False"">
                      <RepeatButton.Template>
                        <ControlTemplate TargetType=""{x:Type RepeatButton}"">
                          <Border Background=""Transparent""/>
                        </ControlTemplate>
                      </RepeatButton.Template>
                    </RepeatButton>
                  </Track.DecreaseRepeatButton>
                  <Track.Thumb>
                    <Thumb>
                      <Thumb.Template>
                        <ControlTemplate TargetType=""{x:Type Thumb}"">
                          <Border x:Name=""thumbBd"" Width=""6"" HorizontalAlignment=""Center"" CornerRadius=""3"" Background=""__SB_THUMB__"" Margin=""0,2""/>
                          <ControlTemplate.Triggers>
                            <Trigger Property=""IsMouseOver"" Value=""True"">
                              <Setter TargetName=""thumbBd"" Property=""Width"" Value=""8""/>
                              <Setter TargetName=""thumbBd"" Property=""CornerRadius"" Value=""4""/>
                              <Setter TargetName=""thumbBd"" Property=""Background"" Value=""__SB_THUMB_HOVER__""/>
                            </Trigger>
                            <Trigger Property=""IsDragging"" Value=""True"">
                              <Setter TargetName=""thumbBd"" Property=""Width"" Value=""8""/>
                              <Setter TargetName=""thumbBd"" Property=""CornerRadius"" Value=""4""/>
                              <Setter TargetName=""thumbBd"" Property=""Background"" Value=""__SB_THUMB_DRAG__""/>
                            </Trigger>
                          </ControlTemplate.Triggers>
                        </ControlTemplate>
                      </Thumb.Template>
                    </Thumb>
                  </Track.Thumb>
                  <Track.IncreaseRepeatButton>
                    <RepeatButton Command=""ScrollBar.PageDownCommand"" Focusable=""False"" IsTabStop=""False"">
                      <RepeatButton.Template>
                        <ControlTemplate TargetType=""{x:Type RepeatButton}"">
                          <Border Background=""Transparent""/>
                        </ControlTemplate>
                      </RepeatButton.Template>
                    </RepeatButton>
                  </Track.IncreaseRepeatButton>
                </Track>
              </Grid>
              <ControlTemplate.Triggers>
                <Trigger Property=""IsMouseOver"" Value=""True"">
                  <Setter TargetName=""trackBg"" Property=""Background"" Value=""__SB_TRACK_HOVER__""/>
                </Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
          </Setter.Value>
        </Setter>
      </Trigger>
      <Trigger Property=""Orientation"" Value=""Horizontal"">
        <Setter Property=""Height"" Value=""10""/>
        <Setter Property=""Width"" Value=""Auto""/>
        <Setter Property=""Template"">
          <Setter.Value>
            <ControlTemplate TargetType=""{x:Type ScrollBar}"">
              <Grid Background=""Transparent"" Height=""10"">
                <Border x:Name=""trackBgH"" Background=""Transparent"" CornerRadius=""4"" Margin=""2,1""/>
                <Track x:Name=""PART_Track"" IsDirectionReversed=""False"">
                  <Track.DecreaseRepeatButton>
                    <RepeatButton Command=""ScrollBar.PageLeftCommand"" Focusable=""False"" IsTabStop=""False"">
                      <RepeatButton.Template>
                        <ControlTemplate TargetType=""{x:Type RepeatButton}"">
                          <Border Background=""Transparent""/>
                        </ControlTemplate>
                      </RepeatButton.Template>
                    </RepeatButton>
                  </Track.DecreaseRepeatButton>
                  <Track.Thumb>
                    <Thumb>
                      <Thumb.Template>
                        <ControlTemplate TargetType=""{x:Type Thumb}"">
                          <Border x:Name=""thumbBdH"" Height=""6"" VerticalAlignment=""Center"" CornerRadius=""3"" Background=""__SB_THUMB__"" Margin=""2,0""/>
                          <ControlTemplate.Triggers>
                            <Trigger Property=""IsMouseOver"" Value=""True"">
                              <Setter TargetName=""thumbBdH"" Property=""Height"" Value=""8""/>
                              <Setter TargetName=""thumbBdH"" Property=""CornerRadius"" Value=""4""/>
                              <Setter TargetName=""thumbBdH"" Property=""Background"" Value=""__SB_THUMB_HOVER__""/>
                            </Trigger>
                            <Trigger Property=""IsDragging"" Value=""True"">
                              <Setter TargetName=""thumbBdH"" Property=""Height"" Value=""8""/>
                              <Setter TargetName=""thumbBdH"" Property=""CornerRadius"" Value=""4""/>
                              <Setter TargetName=""thumbBdH"" Property=""Background"" Value=""__SB_THUMB_DRAG__""/>
                            </Trigger>
                          </ControlTemplate.Triggers>
                        </ControlTemplate>
                      </Thumb.Template>
                    </Thumb>
                  </Track.Thumb>
                  <Track.IncreaseRepeatButton>
                    <RepeatButton Command=""ScrollBar.PageRightCommand"" Focusable=""False"" IsTabStop=""False"">
                      <RepeatButton.Template>
                        <ControlTemplate TargetType=""{x:Type RepeatButton}"">
                          <Border Background=""Transparent""/>
                        </ControlTemplate>
                      </RepeatButton.Template>
                    </RepeatButton>
                  </Track.IncreaseRepeatButton>
                </Track>
              </Grid>
              <ControlTemplate.Triggers>
                <Trigger Property=""IsMouseOver"" Value=""True"">
                  <Setter TargetName=""trackBgH"" Property=""Background"" Value=""__SB_TRACK_HOVER__""/>
                </Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
          </Setter.Value>
        </Setter>
      </Trigger>
    </Style.Triggers>
  </Style>

  <Style TargetType=""{x:Type TextBox}"">
    <Setter Property=""FontFamily"" Value=""__FONT_FAMILY__""/>
    <Setter Property=""FontSize"" Value=""14.5""/>
    <Setter Property=""Background"" Value=""__INPUT_BG__""/>
    <Setter Property=""Foreground"" Value=""__INPUT_FG__""/>
    <Setter Property=""BorderBrush"" Value=""__INPUT_BORDER__""/>
    <Setter Property=""BorderThickness"" Value=""1""/>
    <Setter Property=""CaretBrush"" Value=""__CARET__""/>
    <Setter Property=""SelectionBrush"" Value=""__SEL__""/>
    <Setter Property=""Padding"" Value=""9,4""/>
    <Setter Property=""VerticalContentAlignment"" Value=""Center""/>
    <Setter Property=""SnapsToDevicePixels"" Value=""True""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""{x:Type TextBox}"">
          <Border x:Name=""bd"" CornerRadius=""6"" Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}"" BorderThickness=""{TemplateBinding BorderThickness}"" SnapsToDevicePixels=""True"">
            <ScrollViewer x:Name=""PART_ContentHost"" Margin=""{TemplateBinding Padding}"" VerticalAlignment=""{TemplateBinding VerticalContentAlignment}"" Focusable=""False"" HorizontalScrollBarVisibility=""Hidden"" VerticalScrollBarVisibility=""Hidden""/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsMouseOver"" Value=""True"">
              <Setter TargetName=""bd"" Property=""BorderBrush"" Value=""__INPUT_HOVER_BORDER__""/>
            </Trigger>
            <Trigger Property=""IsKeyboardFocused"" Value=""True"">
              <Setter TargetName=""bd"" Property=""BorderBrush"" Value=""__INPUT_FOCUS_BORDER__""/>
            </Trigger>
            <Trigger Property=""IsEnabled"" Value=""False"">
              <Setter TargetName=""bd"" Property=""Opacity"" Value=""0.5""/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType=""{x:Type PasswordBox}"">
    <Setter Property=""FontFamily"" Value=""__FONT_FAMILY__""/>
    <Setter Property=""FontSize"" Value=""14.5""/>
    <Setter Property=""Background"" Value=""__INPUT_BG__""/>
    <Setter Property=""Foreground"" Value=""__INPUT_FG__""/>
    <Setter Property=""BorderBrush"" Value=""__INPUT_BORDER__""/>
    <Setter Property=""BorderThickness"" Value=""1""/>
    <Setter Property=""CaretBrush"" Value=""__CARET__""/>
    <Setter Property=""SelectionBrush"" Value=""__SEL__""/>
    <Setter Property=""Padding"" Value=""9,4""/>
    <Setter Property=""VerticalContentAlignment"" Value=""Center""/>
    <Setter Property=""SnapsToDevicePixels"" Value=""True""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""{x:Type PasswordBox}"">
          <Border x:Name=""bd"" CornerRadius=""6"" Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}"" BorderThickness=""{TemplateBinding BorderThickness}"" SnapsToDevicePixels=""True"">
            <ScrollViewer x:Name=""PART_ContentHost"" Margin=""{TemplateBinding Padding}"" VerticalAlignment=""{TemplateBinding VerticalContentAlignment}"" Focusable=""False"" HorizontalScrollBarVisibility=""Hidden"" VerticalScrollBarVisibility=""Hidden""/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsMouseOver"" Value=""True"">
              <Setter TargetName=""bd"" Property=""BorderBrush"" Value=""__INPUT_HOVER_BORDER__""/>
            </Trigger>
            <Trigger Property=""IsKeyboardFocused"" Value=""True"">
              <Setter TargetName=""bd"" Property=""BorderBrush"" Value=""__INPUT_FOCUS_BORDER__""/>
            </Trigger>
            <Trigger Property=""IsEnabled"" Value=""False"">
              <Setter TargetName=""bd"" Property=""Opacity"" Value=""0.5""/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType=""{x:Type CheckBox}"">
    <Setter Property=""FontFamily"" Value=""__FONT_FAMILY__""/>
    <Setter Property=""Foreground"" Value=""__INPUT_FG__""/>
    <Setter Property=""Cursor"" Value=""Hand""/>
    <Setter Property=""SnapsToDevicePixels"" Value=""True""/>
    <Setter Property=""VerticalContentAlignment"" Value=""Center""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""{x:Type CheckBox}"">
          <Grid Background=""Transparent"" VerticalAlignment=""{TemplateBinding VerticalContentAlignment}"">
            <Grid.ColumnDefinitions>
              <ColumnDefinition Width=""Auto""/>
              <ColumnDefinition Width=""*""/>
            </Grid.ColumnDefinitions>
            <Border x:Name=""box"" Grid.Column=""0"" Width=""16"" Height=""16"" CornerRadius=""4"" Background=""__CB_IDLE_BG__"" BorderBrush=""__CB_IDLE_BORDER__"" BorderThickness=""1"" Margin=""0,0,8,0"" VerticalAlignment=""Center"">
              <Path x:Name=""checkMark"" Data=""M 3 8.2 L 6.3 11.4 L 12.8 4.6"" Stroke=""#FFFFFF"" StrokeThickness=""2"" StrokeStartLineCap=""Round"" StrokeEndLineCap=""Round"" StrokeLineJoin=""Round"" Visibility=""Collapsed""/>
            </Border>
            <ContentPresenter Grid.Column=""1"" VerticalAlignment=""Center"" HorizontalAlignment=""Left"" RecognizesAccessKey=""True""/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsMouseOver"" Value=""True"">
              <Setter TargetName=""box"" Property=""BorderBrush"" Value=""__CB_HOVER_BORDER__""/>
            </Trigger>
            <Trigger Property=""IsChecked"" Value=""True"">
              <Setter TargetName=""box"" Property=""BorderBrush"" Value=""__CB_CHECK_BORDER__""/>
              <Setter TargetName=""box"" Property=""Background"">
                <Setter.Value>
                  <LinearGradientBrush StartPoint=""0,0"" EndPoint=""1,1"">
                    <GradientStop Color=""__CB_CHECK_START__"" Offset=""0""/>
                    <GradientStop Color=""__CB_CHECK_END__"" Offset=""1""/>
                  </LinearGradientBrush>
                </Setter.Value>
              </Setter>
              <Setter TargetName=""checkMark"" Property=""Visibility"" Value=""Visible""/>
            </Trigger>
            <Trigger Property=""IsEnabled"" Value=""False"">
              <Setter Property=""Opacity"" Value=""0.5""/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType=""{x:Type ComboBoxItem}"">
    <Setter Property=""FontFamily"" Value=""__FONT_FAMILY__""/>
    <Setter Property=""FontSize"" Value=""14.5""/>
    <Setter Property=""Foreground"" Value=""__INPUT_FG__""/>
    <Setter Property=""Background"" Value=""Transparent""/>
    <Setter Property=""Padding"" Value=""10,8""/>
    <Setter Property=""Margin"" Value=""4,1.5""/>
    <Setter Property=""VerticalContentAlignment"" Value=""Center""/>
    <Setter Property=""Cursor"" Value=""Hand""/>
    <Setter Property=""SnapsToDevicePixels"" Value=""True""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""{x:Type ComboBoxItem}"">
          <Border x:Name=""itemBd"" CornerRadius=""5"" Background=""{TemplateBinding Background}"" Padding=""{TemplateBinding Padding}"">
            <ContentPresenter VerticalAlignment=""Center"" HorizontalAlignment=""Left""/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsHighlighted"" Value=""True"">
              <Setter TargetName=""itemBd"" Property=""Background"" Value=""__ITEM_HOVER__""/>
            </Trigger>
            <Trigger Property=""IsSelected"" Value=""True"">
              <Setter TargetName=""itemBd"" Property=""Background"" Value=""__ITEM_SELECTED__""/>
              <Setter Property=""Foreground"" Value=""__ITEM_SELECTED_FG__""/>
            </Trigger>
            <Trigger Property=""IsEnabled"" Value=""False"">
              <Setter Property=""Opacity"" Value=""0.45""/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType=""{x:Type ComboBox}"">
    <Setter Property=""FontFamily"" Value=""__FONT_FAMILY__""/>
    <Setter Property=""FontSize"" Value=""14.5""/>
    <Setter Property=""Background"" Value=""__INPUT_BG__""/>
    <Setter Property=""Foreground"" Value=""__INPUT_FG__""/>
    <Setter Property=""BorderBrush"" Value=""__INPUT_BORDER__""/>
    <Setter Property=""BorderThickness"" Value=""1""/>
    <Setter Property=""Padding"" Value=""10,0,6,0""/>
    <Setter Property=""VerticalContentAlignment"" Value=""Center""/>
    <Setter Property=""SnapsToDevicePixels"" Value=""True""/>
    <Setter Property=""ScrollViewer.HorizontalScrollBarVisibility"" Value=""Auto""/>
    <Setter Property=""ScrollViewer.VerticalScrollBarVisibility"" Value=""Auto""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""{x:Type ComboBox}"">
          <Grid>
            <Border x:Name=""bd"" CornerRadius=""6"" Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}"" BorderThickness=""{TemplateBinding BorderThickness}"" SnapsToDevicePixels=""True"">
              <Grid>
                <Grid.ColumnDefinitions>
                  <ColumnDefinition Width=""*""/>
                  <ColumnDefinition Width=""28""/>
                </Grid.ColumnDefinitions>
                <ToggleButton x:Name=""ToggleButton"" Grid.ColumnSpan=""2"" Focusable=""False"" ClickMode=""Press"" IsChecked=""{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}"" Cursor=""Hand"">
                  <ToggleButton.Template>
                    <ControlTemplate TargetType=""{x:Type ToggleButton}"">
                      <Border Background=""Transparent""/>
                    </ControlTemplate>
                  </ToggleButton.Template>
                </ToggleButton>
                <ContentPresenter x:Name=""ContentSite"" Grid.Column=""0"" IsHitTestVisible=""False"" Content=""{TemplateBinding SelectionBoxItem}"" ContentTemplate=""{TemplateBinding SelectionBoxItemTemplate}"" ContentTemplateSelector=""{TemplateBinding ItemTemplateSelector}"" Margin=""{TemplateBinding Padding}"" VerticalAlignment=""Center"" HorizontalAlignment=""Left""/>
                <TextBox x:Name=""PART_EditableTextBox"" Grid.Column=""0"" Visibility=""Hidden"" Background=""Transparent"" Foreground=""{TemplateBinding Foreground}"" CaretBrush=""__CARET__"" SelectionBrush=""__SEL__"" BorderThickness=""0"" Padding=""8,0,2,0"" VerticalContentAlignment=""Center"" Focusable=""True"" IsReadOnly=""{TemplateBinding IsReadOnly}"">
                  <TextBox.Template>
                    <ControlTemplate TargetType=""{x:Type TextBox}"">
                      <ScrollViewer x:Name=""PART_ContentHost"" Margin=""{TemplateBinding Padding}"" VerticalAlignment=""Center"" Focusable=""False"" HorizontalScrollBarVisibility=""Hidden"" VerticalScrollBarVisibility=""Hidden""/>
                    </ControlTemplate>
                  </TextBox.Template>
                </TextBox>
                <Path x:Name=""arrow"" Grid.Column=""1"" Data=""M 0 0 L 4 4 L 8 0"" Stroke=""__ARROW_IDLE__"" StrokeThickness=""1.5"" StrokeStartLineCap=""Round"" StrokeEndLineCap=""Round"" StrokeLineJoin=""Round"" HorizontalAlignment=""Center"" VerticalAlignment=""Center"" IsHitTestVisible=""False"" RenderTransformOrigin=""0.5,0.5"">
                  <Path.RenderTransform>
                    <RotateTransform Angle=""0""/>
                  </Path.RenderTransform>
                </Path>
              </Grid>
            </Border>
            <Popup x:Name=""PART_Popup"" Placement=""Bottom"" IsOpen=""{TemplateBinding IsDropDownOpen}"" AllowsTransparency=""True"" Focusable=""False"" PopupAnimation=""Fade"">
              <Grid x:Name=""DropDown"" SnapsToDevicePixels=""True"" MinWidth=""{TemplateBinding ActualWidth}"" MaxHeight=""{TemplateBinding MaxDropDownHeight}"" Margin=""0,4,0,10"">
                <Border x:Name=""DropDownBorder"" Background=""__POPUP_BG__"" BorderBrush=""__POPUP_BORDER__"" BorderThickness=""1"" CornerRadius=""8"" Padding=""0,4"">
                  __POPUP_EFFECT__
                  <ScrollViewer SnapsToDevicePixels=""True"" VerticalScrollBarVisibility=""Auto"" HorizontalScrollBarVisibility=""Disabled"">
                    <StackPanel IsItemsHost=""True"" KeyboardNavigation.DirectionalNavigation=""Contained""/>
                  </ScrollViewer>
                </Border>
              </Grid>
            </Popup>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsEditable"" Value=""True"">
              <Setter TargetName=""ContentSite"" Property=""Visibility"" Value=""Hidden""/>
              <Setter TargetName=""PART_EditableTextBox"" Property=""Visibility"" Value=""Visible""/>
              <Setter Property=""IsTabStop"" Value=""False""/>
            </Trigger>
            <Trigger Property=""IsMouseOver"" Value=""True"">
              <Setter TargetName=""bd"" Property=""BorderBrush"" Value=""__INPUT_FOCUS_BORDER__""/>
              <Setter TargetName=""arrow"" Property=""Stroke"" Value=""__ARROW_HOVER__""/>
            </Trigger>
            <Trigger Property=""IsKeyboardFocusWithin"" Value=""True"">
              <Setter TargetName=""bd"" Property=""BorderBrush"" Value=""__INPUT_FOCUS_BORDER__""/>
            </Trigger>
            <Trigger Property=""IsDropDownOpen"" Value=""True"">
              <Setter TargetName=""bd"" Property=""BorderBrush"" Value=""__INPUT_FOCUS_BORDER__""/>
              <Setter TargetName=""arrow"" Property=""Stroke"" Value=""__ARROW_OPEN__""/>
              <Setter TargetName=""arrow"" Property=""RenderTransform"">
                <Setter.Value>
                  <RotateTransform Angle=""180""/>
                </Setter.Value>
              </Setter>
            </Trigger>
            <Trigger Property=""IsEnabled"" Value=""False"">
              <Setter TargetName=""bd"" Property=""Opacity"" Value=""0.5""/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType=""{x:Type Slider}"">
    <Setter Property=""SnapsToDevicePixels"" Value=""True""/>
    <Setter Property=""Cursor"" Value=""Hand""/>
    <Setter Property=""Height"" Value=""22""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""{x:Type Slider}"">
          <Grid VerticalAlignment=""Center"">
            <Border Height=""4"" CornerRadius=""2"" Background=""__SL_TRACK_BG__"" VerticalAlignment=""Center""/>
            <Track x:Name=""PART_Track"">
              <Track.DecreaseRepeatButton>
                <RepeatButton Command=""Slider.DecreaseLarge"" Focusable=""False"" IsTabStop=""False"">
                  <RepeatButton.Template>
                    <ControlTemplate TargetType=""{x:Type RepeatButton}"">
                      <Border Height=""4"" CornerRadius=""2"" VerticalAlignment=""Center"">
                        <Border.Background>
                          <LinearGradientBrush StartPoint=""0,0"" EndPoint=""1,0"">
                            <GradientStop Color=""__SL_FILL_START__"" Offset=""0""/>
                            <GradientStop Color=""__SL_FILL_END__"" Offset=""1""/>
                          </LinearGradientBrush>
                        </Border.Background>
                      </Border>
                    </ControlTemplate>
                  </RepeatButton.Template>
                </RepeatButton>
              </Track.DecreaseRepeatButton>
              <Track.IncreaseRepeatButton>
                <RepeatButton Command=""Slider.IncreaseLarge"" Focusable=""False"" IsTabStop=""False"">
                  <RepeatButton.Template>
                    <ControlTemplate TargetType=""{x:Type RepeatButton}"">
                      <Border Height=""14"" Background=""Transparent""/>
                    </ControlTemplate>
                  </RepeatButton.Template>
                </RepeatButton>
              </Track.IncreaseRepeatButton>
              <Track.Thumb>
                <Thumb>
                  <Thumb.Template>
                    <ControlTemplate TargetType=""{x:Type Thumb}"">
                      <Ellipse x:Name=""slThumb"" Width=""14"" Height=""14"" Fill=""__SL_THUMB_BG__"" Stroke=""__SL_THUMB_BORDER__"" StrokeThickness=""2""/>
                      <ControlTemplate.Triggers>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                          <Setter TargetName=""slThumb"" Property=""Stroke"" Value=""__SL_THUMB_HOVER_BORDER__""/>
                          <Setter TargetName=""slThumb"" Property=""Width"" Value=""16""/>
                          <Setter TargetName=""slThumb"" Property=""Height"" Value=""16""/>
                        </Trigger>
                        <Trigger Property=""IsDragging"" Value=""True"">
                          <Setter TargetName=""slThumb"" Property=""Stroke"" Value=""__SL_THUMB_HOVER_BORDER__""/>
                          <Setter TargetName=""slThumb"" Property=""Width"" Value=""16""/>
                          <Setter TargetName=""slThumb"" Property=""Height"" Value=""16""/>
                        </Trigger>
                      </ControlTemplate.Triggers>
                    </ControlTemplate>
                  </Thumb.Template>
                </Thumb>
              </Track.Thumb>
            </Track>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

</ResourceDictionary>";

            string escapedFont = System.Security.SecurityElement.Escape(UiFonts.XamlFontFamilyValue) ?? UiFonts.FallbackChain;
            xaml = xaml
                .Replace("__FONT_FAMILY__", escapedFont)
                .Replace("__SB_TRACK_HOVER__", sbTrackHover)
                .Replace("__SB_THUMB__", sbThumb)
                .Replace("__SB_THUMB_HOVER__", sbThumbHover)
                .Replace("__SB_THUMB_DRAG__", sbThumbDrag)
                .Replace("__INPUT_BG__", inputBg)
                .Replace("__INPUT_BORDER__", inputBorder)
                .Replace("__INPUT_HOVER_BORDER__", inputHoverBorder)
                .Replace("__INPUT_FOCUS_BORDER__", inputFocusBorder)
                .Replace("__INPUT_FG__", inputFg)
                .Replace("__CARET__", caretColor)
                .Replace("__SEL__", selColor)
                .Replace("__ARROW_IDLE__", arrowIdle)
                .Replace("__ARROW_HOVER__", arrowHover)
                .Replace("__ARROW_OPEN__", arrowOpen)
                .Replace("__POPUP_BG__", popupBg)
                .Replace("__POPUP_BORDER__", popupBorder)
                .Replace("__POPUP_EFFECT__", popupEffectXml)
                .Replace("__ITEM_HOVER__", itemHover)
                .Replace("__ITEM_SELECTED__", itemSelected)
                .Replace("__ITEM_SELECTED_FG__", itemSelectedFg)
                .Replace("__CB_IDLE_BG__", cbIdleBg)
                .Replace("__CB_IDLE_BORDER__", cbIdleBorder)
                .Replace("__CB_HOVER_BORDER__", cbHoverBorder)
                .Replace("__CB_CHECK_START__", cbCheckStart)
                .Replace("__CB_CHECK_END__", cbCheckEnd)
                .Replace("__CB_CHECK_BORDER__", cbCheckBorder)
                .Replace("__SL_TRACK_BG__", slTrackBg)
                .Replace("__SL_FILL_START__", slFillStart)
                .Replace("__SL_FILL_END__", slFillEnd)
                .Replace("__SL_THUMB_BG__", slThumbBg)
                .Replace("__SL_THUMB_BORDER__", slThumbBorder)
                .Replace("__SL_THUMB_HOVER_BORDER__", slThumbHoverBorder);

            return (ResourceDictionary)XamlReader.Parse(xaml);
        }

        private const string ToolTipMarkerKey = "__GravityCoreSidebarToolTipDict__";

        public static void ApplySidebarToolTipStyle(FrameworkElement host, UiPalette p, bool dockRight)
        {
            if (host == null || p == null) return;
            try
            {
                bool dark = p.IsDark;
                bool glow = p.EnableGlow;

                string bg = dark ? "#23252C" : "#FFFFFF";
                string border = dark ? "#3E424E" : "#CBD5E1";
                string fg = dark ? "#E5E7EB" : "#1C2B4E";
                string placement = dockRight ? "Left" : "Right";
                string hOffset = dockRight ? "-10" : "10";
                string effectXml = glow
                    ? (dark
                        ? "<Border.Effect><DropShadowEffect Color=\"#000000\" Opacity=\"0.45\" BlurRadius=\"10\" ShadowDepth=\"3\" Direction=\"270\"/></Border.Effect>"
                        : "<Border.Effect><DropShadowEffect Color=\"#1E3A8A\" Opacity=\"0.16\" BlurRadius=\"10\" ShadowDepth=\"3\" Direction=\"270\"/></Border.Effect>")
                    : string.Empty;

                string xaml = @"<ResourceDictionary xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"">
  <Style TargetType=""{x:Type ToolTip}"">
    <Setter Property=""Background"" Value=""Transparent""/>
    <Setter Property=""BorderThickness"" Value=""0""/>
    <Setter Property=""Padding"" Value=""0""/>
    <Setter Property=""HasDropShadow"" Value=""False""/>
    <Setter Property=""SnapsToDevicePixels"" Value=""True""/>
    <Setter Property=""Placement"" Value=""__PLACEMENT__""/>
    <Setter Property=""HorizontalOffset"" Value=""__HOFFSET__""/>
    <Setter Property=""VerticalOffset"" Value=""0""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""{x:Type ToolTip}"">
          <Border Margin=""8"" CornerRadius=""6"" Background=""__BG__"" BorderBrush=""__BORDER__"" BorderThickness=""1"" Padding=""12,8"">
            __EFFECT__
            <ContentPresenter>
              <ContentPresenter.Resources>
                <Style TargetType=""{x:Type TextBlock}"">
                  <Setter Property=""Foreground"" Value=""__FG__""/>
                  <Setter Property=""FontSize"" Value=""14.5""/>
                  <Setter Property=""LineHeight"" Value=""21""/>
                  <Setter Property=""FontWeight"" Value=""Normal""/>
                  <Setter Property=""FontFamily"" Value=""__FONT_FAMILY__""/>
                </Style>
              </ContentPresenter.Resources>
            </ContentPresenter>
          </Border>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>";

                string escapedFont = System.Security.SecurityElement.Escape(UiFonts.XamlFontFamilyValue) ?? UiFonts.FallbackChain;
                xaml = xaml
                    .Replace("__FONT_FAMILY__", escapedFont)
                    .Replace("__PLACEMENT__", placement)
                    .Replace("__HOFFSET__", hOffset)
                    .Replace("__BG__", bg)
                    .Replace("__BORDER__", border)
                    .Replace("__FG__", fg)
                    .Replace("__EFFECT__", effectXml);

                ResourceDictionary dict = (ResourceDictionary)XamlReader.Parse(xaml);
                dict[ToolTipMarkerKey] = true;

                ResourceDictionary target = host.Resources;
                if (target == null)
                {
                    target = new ResourceDictionary();
                    host.Resources = target;
                }
                for (int i = target.MergedDictionaries.Count - 1; i >= 0; i--)
                {
                    ResourceDictionary md = target.MergedDictionaries[i];
                    if (md != null && md.Contains(ToolTipMarkerKey))
                    {
                        target.MergedDictionaries.RemoveAt(i);
                    }
                }
                target.MergedDictionaries.Add(dict);
            }
            catch (Exception ex)
            {
                Logger.Error("DialogStyles.ApplySidebarToolTipStyle failed", ex);
            }
        }
    }

    public class ContextMenuEntry
    {
        public bool IsHeader;
        public bool IsDivider;
        public bool IsDanger;
        public bool IsDisabled;
        public bool IsActiveDot;
        public string Label;
        public string Subtitle;
        public UIElement Icon;
        public Action OnClick;
        public List<ContextMenuEntry> SubItems;

        public static ContextMenuEntry Header(string title, string subtitle)
        {
            ContextMenuEntry e = new ContextMenuEntry();
            e.IsHeader = true;
            e.Label = title;
            e.Subtitle = subtitle;
            return e;
        }

        public static ContextMenuEntry Divider()
        {
            ContextMenuEntry e = new ContextMenuEntry();
            e.IsDivider = true;
            return e;
        }

        public static ContextMenuEntry Item(string label, UIElement icon, bool danger, Action onClick)
        {
            return Item(label, icon, danger, false, onClick);
        }

        public static ContextMenuEntry Item(string label, UIElement icon, bool danger, bool disabled, Action onClick)
        {
            ContextMenuEntry e = new ContextMenuEntry();
            e.Label = label;
            e.Icon = icon;
            e.IsDanger = danger;
            e.IsDisabled = disabled;
            e.OnClick = onClick;
            return e;
        }

        public static ContextMenuEntry SubMenu(string label, UIElement icon, List<ContextMenuEntry> subItems)
        {
            ContextMenuEntry e = new ContextMenuEntry();
            e.Label = label;
            e.Icon = icon;
            e.SubItems = subItems;
            return e;
        }

        public static ContextMenuEntry SubWindow(string label, bool isCurrent, Action onClick)
        {
            ContextMenuEntry e = new ContextMenuEntry();
            e.Label = label;
            e.IsActiveDot = isCurrent;
            e.OnClick = onClick;
            return e;
        }
    }

    public class FloatingContextMenu : Window
    {
        private bool _closing;
        private FloatingContextMenu _parentMenu;
        private FloatingContextMenu _activeSubMenu;
        private Border _activeSubRow;
        private System.Windows.Threading.DispatcherTimer _closeCheckTimer;
        private readonly UiPalette _palette;

        public FloatingContextMenu(List<ContextMenuEntry> entries, UiPalette p, Point screenPtPx)
            : this(entries, p, screenPtPx, null, null)
        {
        }

        private FloatingContextMenu(List<ContextMenuEntry> entries, UiPalette p, Point screenPtPx, FloatingContextMenu parentMenu, Rect? anchorDipRect)
        {
            _palette = p;
            _parentMenu = parentMenu;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            ResizeMode = ResizeMode.NoResize;
            FontFamily = UiFonts.Primary;
            UiFonts.ApplyTextOptions(this);

            SolidColorBrush sepBrush = p.IsDark ? UiPalette.Brush("#2F333D") : UiPalette.Brush("#E2E8F0");
            SolidColorBrush dangerBrush = p.IsDark ? UiPalette.Brush("#F87171") : UiPalette.Brush("#DC2626");
            SolidColorBrush subBg = p.IsDark ? UiPalette.Brush("#1F222A") : p.Paper;
            SolidColorBrush subBorder = p.IsDark ? UiPalette.Brush("#343946") : p.MenuBorder;

            Border outer = new Border();
            outer.Margin = new Thickness(12);
            outer.MinWidth = 252;
            outer.MaxWidth = 348;
            outer.Background = subBg;
            outer.CornerRadius = new CornerRadius(12);
            outer.BorderBrush = subBorder;
            outer.BorderThickness = new Thickness(1);
            outer.Padding = new Thickness(6);
            outer.Effect = p.CreateShadow();

            StackPanel stack = new StackPanel();
            for (int i = 0; i < entries.Count; i++)
            {
                ContextMenuEntry entry = entries[i];
                if (entry.IsDivider)
                {
                    Border sep = new Border();
                    sep.Height = 1;
                    sep.Margin = new Thickness(8, 5, 8, 5);
                    sep.Background = sepBrush;
                    stack.Children.Add(sep);
                }
                else if (entry.IsHeader)
                {
                    StackPanel hdr = new StackPanel();
                    hdr.Margin = new Thickness(10, 6, 10, 5);
                    TextBlock t1 = new TextBlock();
                    t1.Text = entry.Label;
                    t1.FontSize = 15.5;
                    t1.FontWeight = FontWeights.Medium;
                    t1.Foreground = p.Ink;
                    t1.TextTrimming = TextTrimming.CharacterEllipsis;
                    hdr.Children.Add(t1);
                    if (!string.IsNullOrEmpty(entry.Subtitle))
                    {
                        TextBlock t2 = new TextBlock();
                        t2.Text = entry.Subtitle;
                        t2.FontSize = 13.5;
                        t2.Foreground = p.Minor;
                        t2.Margin = new Thickness(0, 2, 0, 0);
                        t2.TextTrimming = TextTrimming.CharacterEllipsis;
                        hdr.Children.Add(t2);
                    }
                    stack.Children.Add(hdr);
                }
                else
                {
                    bool hasSub = entry.SubItems != null && entry.SubItems.Count > 0;
                    bool disabled = entry.IsDisabled;

                    Border row = new Border();
                    row.CornerRadius = new CornerRadius(8);
                    row.Padding = new Thickness(10, 8, 10, 8);
                    row.Background = Brushes.Transparent;
                    row.Cursor = disabled ? Cursors.Arrow : Cursors.Hand;
                    row.Opacity = disabled ? 0.42 : 1.0;

                    DockPanel dp = new DockPanel();
                    dp.LastChildFill = true;

                    // Fixed 18x18 icon slot for strict text baseline alignment across all items
                    Grid iconSlot = new Grid();
                    iconSlot.Width = 18;
                    iconSlot.Height = 18;
                    iconSlot.Margin = new Thickness(0, 0, 10, 0);
                    iconSlot.VerticalAlignment = VerticalAlignment.Center;
                    if (entry.Icon != null)
                    {
                        Viewbox vb = new Viewbox();
                        vb.Width = 15;
                        vb.Height = 15;
                        vb.Stretch = Stretch.Uniform;
                        vb.Child = entry.Icon;
                        vb.HorizontalAlignment = HorizontalAlignment.Center;
                        vb.VerticalAlignment = VerticalAlignment.Center;
                        iconSlot.Children.Add(vb);
                    }
                    else
                    {
                        Ellipse dot = new Ellipse();
                        dot.Width = 7;
                        dot.Height = 7;
                        dot.HorizontalAlignment = HorizontalAlignment.Center;
                        dot.VerticalAlignment = VerticalAlignment.Center;
                        dot.Fill = entry.IsActiveDot ? p.Accent : Brushes.Transparent;
                        dot.Stroke = entry.IsActiveDot ? Brushes.Transparent : p.Minor;
                        dot.StrokeThickness = entry.IsActiveDot ? 0 : 1;
                        iconSlot.Children.Add(dot);
                    }
                    DockPanel.SetDock(iconSlot, Dock.Left);
                    dp.Children.Add(iconSlot);

                    if (hasSub)
                    {
                        Path chev = new Path();
                        chev.Data = Geometry.Parse("M 0 0 L 4.5 4 L 0 8");
                        chev.Stroke = p.Minor;
                        chev.StrokeThickness = 1.4;
                        chev.StrokeStartLineCap = PenLineCap.Round;
                        chev.StrokeEndLineCap = PenLineCap.Round;
                        chev.StrokeLineJoin = PenLineJoin.Round;
                        chev.Margin = new Thickness(10, 0, 2, 0);
                        chev.VerticalAlignment = VerticalAlignment.Center;
                        DockPanel.SetDock(chev, Dock.Right);
                        dp.Children.Add(chev);
                    }

                    TextBlock lbl = new TextBlock();
                    lbl.Text = entry.Label;
                    lbl.FontSize = 15;
                    lbl.Foreground = entry.IsDanger ? dangerBrush : p.Ink;
                    lbl.TextTrimming = TextTrimming.CharacterEllipsis;
                    lbl.VerticalAlignment = VerticalAlignment.Center;
                    dp.Children.Add(lbl);

                    row.Child = dp;
                    ContextMenuEntry captured = entry;

                    if (!disabled)
                    {
                        row.MouseEnter += delegate(object s, MouseEventArgs e)
                        {
                            row.Background = p.Hover;
                            if (hasSub)
                            {
                                OpenSubMenu(row, captured.SubItems);
                            }
                            else
                            {
                                CloseSubMenu();
                            }
                        };
                        row.MouseLeave += delegate(object s, MouseEventArgs e)
                        {
                            if (_activeSubRow != row)
                                row.Background = Brushes.Transparent;
                        };
                        row.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                        {
                            if (hasSub)
                            {
                                OpenSubMenu(row, captured.SubItems);
                                e.Handled = true;
                                return;
                            }
                            CloseHierarchy();
                            if (captured.OnClick != null) captured.OnClick();
                        };
                    }
                    stack.Children.Add(row);
                }
            }

            outer.Child = stack;
            Content = outer;

            _closeCheckTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background, Dispatcher);
            _closeCheckTimer.Interval = TimeSpan.FromMilliseconds(90);
            _closeCheckTimer.Tick += delegate(object s, EventArgs e)
            {
                _closeCheckTimer.Stop();
                if (!IsAnyMenuInHierarchyActive())
                {
                    CloseHierarchy();
                }
            };

            Deactivated += delegate(object s, EventArgs e)
            {
                if (_closing) return;
                _closeCheckTimer.Stop();
                _closeCheckTimer.Start();
            };

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    if (_parentMenu != null)
                        SafeCloseSelf();
                    else
                        CloseHierarchy();
                }
            };

            Loaded += delegate(object s, RoutedEventArgs e)
            {
                double dpiScale = 1.0;
                PresentationSource src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null)
                {
                    dpiScale = src.CompositionTarget.TransformToDevice.M11;
                }

                Rect wa = SystemParameters.WorkArea;
                double lx;
                double ly;
                if (anchorDipRect.HasValue)
                {
                    Rect ar = anchorDipRect.Value;
                    lx = ar.Right - 10;
                    ly = ar.Top - 16;
                    if (lx + ActualWidth > wa.Right)
                        lx = ar.Left - ActualWidth + 10;
                }
                else
                {
                    lx = screenPtPx.X / dpiScale - 4;
                    ly = screenPtPx.Y / dpiScale - 4;
                }

                if (lx + ActualWidth > wa.Right) lx = wa.Right - ActualWidth;
                if (ly + ActualHeight > wa.Bottom) ly = wa.Bottom - ActualHeight;
                if (lx < wa.Left) lx = wa.Left;
                if (ly < wa.Top) ly = wa.Top;

                Left = lx;
                Top = ly;
                if (_parentMenu == null)
                    Activate();
            };
        }

        private void OpenSubMenu(Border anchorRow, List<ContextMenuEntry> subItems)
        {
            if (_activeSubRow == anchorRow && _activeSubMenu != null && !_activeSubMenu._closing) return;
            CloseSubMenu();
            if (subItems == null || subItems.Count == 0) return;

            try
            {
                Point tl = anchorRow.PointToScreen(new Point(0, 0));
                Point br = anchorRow.PointToScreen(new Point(anchorRow.ActualWidth, anchorRow.ActualHeight));
                double dpiScale = 1.0;
                PresentationSource src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null)
                    dpiScale = src.CompositionTarget.TransformToDevice.M11;

                Rect anchorDip = new Rect(
                    tl.X / dpiScale,
                    tl.Y / dpiScale,
                    (br.X - tl.X) / dpiScale,
                    (br.Y - tl.Y) / dpiScale);

                _activeSubRow = anchorRow;
                _activeSubMenu = new FloatingContextMenu(subItems, _palette, new Point(0, 0), this, anchorDip);
                _activeSubMenu.Closed += delegate(object s, EventArgs e)
                {
                    if (_activeSubRow != null)
                    {
                        _activeSubRow.Background = Brushes.Transparent;
                        _activeSubRow = null;
                    }
                    _activeSubMenu = null;
                };
                _activeSubMenu.Show();
            }
            catch { }
        }

        private void CloseSubMenu()
        {
            if (_activeSubMenu != null)
            {
                FloatingContextMenu sub = _activeSubMenu;
                _activeSubMenu = null;
                sub.SafeCloseSelf();
            }
            if (_activeSubRow != null)
            {
                _activeSubRow.Background = Brushes.Transparent;
                _activeSubRow = null;
            }
        }

        private FloatingContextMenu GetRootMenu()
        {
            FloatingContextMenu cur = this;
            while (cur._parentMenu != null) cur = cur._parentMenu;
            return cur;
        }

        private bool IsAnyMenuInHierarchyActive()
        {
            FloatingContextMenu cur = GetRootMenu();
            while (cur != null)
            {
                if (!cur._closing && cur.IsActive) return true;
                cur = cur._activeSubMenu;
            }
            return false;
        }

        private void CloseHierarchy()
        {
            FloatingContextMenu root = GetRootMenu();
            root.SafeCloseSelf();
        }

        private void SafeCloseSelf()
        {
            if (_closing) return;
            _closing = true;
            if (_closeCheckTimer != null) _closeCheckTimer.Stop();
            CloseSubMenu();
            try { Close(); } catch { }
        }
    }

    public class StatusToastWindow : Window
    {
        private readonly TextBlock _text;
        private readonly Border _pill;
        private readonly System.Windows.Threading.DispatcherTimer _hideTimer;
        private bool _closing;

        public StatusToastWindow(UiPalette p)
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            IsHitTestVisible = false;
            FontFamily = UiFonts.Primary;
            UiFonts.ApplyTextOptions(this);
            Opacity = 0.0;

            _pill = new Border();
            _pill.Margin = new Thickness(12);
            _pill.CornerRadius = new CornerRadius(12);
            _pill.Padding = new Thickness(18, 10, 18, 10);
            _pill.MaxWidth = 580;
            _pill.Background = p.IsDark
                ? new SolidColorBrush(Color.FromArgb(232, 32, 35, 44))
                : new SolidColorBrush(Color.FromArgb(245, 255, 255, 255));
            _pill.BorderBrush = p.IsDark
                ? new SolidColorBrush(Color.FromArgb(110, 91, 138, 247))
                : new SolidColorBrush(Color.FromArgb(140, 59, 130, 246));
            _pill.BorderThickness = new Thickness(1);
            if (p.EnableGlow)
            {
                _pill.Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(0, 0, 0),
                    Opacity = p.IsDark ? 0.42 : 0.16,
                    BlurRadius = 14,
                    ShadowDepth = 3,
                    Direction = 270
                };
            }

            _text = new TextBlock();
            _text.FontSize = 14.8;
            _text.LineHeight = 22;
            _text.FontWeight = FontWeights.Medium;
            _text.Foreground = p.IsDark ? UiPalette.Brush("#F3F4F6") : UiPalette.Brush("#1E293B");
            _text.TextWrapping = TextWrapping.Wrap;
            _text.TextAlignment = TextAlignment.Center;
            _pill.Child = _text;
            Content = _pill;

            SourceInitialized += delegate(object s, EventArgs e)
            {
                try
                {
                    IntPtr h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                    long ex = NativeMethods.GetWindowLongPtrValue(h, NativeMethods.GWL_EXSTYLE);
                    ex |= (long)(NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_TOOLWINDOW);
                    NativeMethods.SetWindowLongPtrValue(h, NativeMethods.GWL_EXSTYLE, ex);
                }
                catch { }
            };

            _hideTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background, Dispatcher);
            _hideTimer.Interval = TimeSpan.FromMilliseconds(3200);
            _hideTimer.Tick += delegate(object s, EventArgs e)
            {
                _hideTimer.Stop();
                FadeOutAndClose();
            };
        }

        public void ShowMessage(string message, Window hostWindow)
        {
            if (_closing) return;
            _text.Text = message ?? string.Empty;
            UpdateLayout();
            PositionAboveHostBottom(hostWindow);
            if (!IsVisible) Show();
            PositionAboveHostBottom(hostWindow);

            DoubleAnimation fadeIn = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(150));
            BeginAnimation(OpacityProperty, fadeIn);
            _hideTimer.Stop();
            _hideTimer.Start();
        }

        private void PositionAboveHostBottom(Window hostWindow)
        {
            try
            {
                double areaLeft;
                double areaRight;
                double areaBottom;
                if (hostWindow != null && hostWindow.IsVisible && hostWindow.WindowState != WindowState.Minimized)
                {
                    double w = hostWindow.ActualWidth > 0 ? hostWindow.ActualWidth : hostWindow.Width;
                    double h = hostWindow.ActualHeight > 0 ? hostWindow.ActualHeight : hostWindow.Height;
                    areaLeft = hostWindow.Left;
                    areaRight = hostWindow.Left + w;
                    areaBottom = hostWindow.Top + h;
                }
                else
                {
                    Rect wa = SystemParameters.WorkArea;
                    areaLeft = wa.Left;
                    areaRight = wa.Right;
                    areaBottom = wa.Bottom;
                }
                double winW = ActualWidth > 0 ? ActualWidth : 280;
                double winH = ActualHeight > 0 ? ActualHeight : 54;
                Left = areaLeft + (areaRight - areaLeft - winW) / 2.0;
                Top = areaBottom - winH - 28;
            }
            catch { }
        }

        private void FadeOutAndClose()
        {
            if (_closing) return;
            _closing = true;
            DoubleAnimation fadeOut = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(220));
            fadeOut.Completed += delegate(object s, EventArgs e)
            {
                try { Close(); } catch { }
            };
            BeginAnimation(OpacityProperty, fadeOut);
        }
    }

    public class AnimatedSplitIcon : Canvas
    {
        private readonly TranslateTransform _shiftA = new TranslateTransform(0, 0);
        private readonly TranslateTransform _shiftB = new TranslateTransform(0, 0);
        private readonly bool _vertical;

        public AnimatedSplitIcon(UiPalette palette, bool active, bool vertical)
        {
            _vertical = vertical;
            Width = 20;
            Height = 20;
            ClipToBounds = false;

            Color accentCol = palette.Indicator.Color;
            Color fgCol = active ? accentCol : palette.RailIcon.Color;
            SolidColorBrush leftStroke = new SolidColorBrush(fgCol);
            leftStroke.Freeze();
            SolidColorBrush rightStroke = active
                ? leftStroke
                : new SolidColorBrush(Color.FromArgb(205, fgCol.R, fgCol.G, fgCol.B));
            rightStroke.Freeze();

            SolidColorBrush fillA = active
                ? new SolidColorBrush(Color.FromArgb(95, accentCol.R, accentCol.G, accentCol.B))
                : new SolidColorBrush(Color.FromArgb(52, fgCol.R, fgCol.G, fgCol.B));
            fillA.Freeze();

            SolidColorBrush fillB = active
                ? new SolidColorBrush(Color.FromArgb(62, accentCol.R, accentCol.G, accentCol.B))
                : new SolidColorBrush(Color.FromArgb(24, fgCol.R, fgCol.G, fgCol.B));
            fillB.Freeze();

            if (!vertical)
            {
                Canvas paneA = new Canvas { RenderTransform = _shiftA };
                Rectangle ra = new Rectangle { Width = 7.6, Height = 14.0, RadiusX = 2.2, RadiusY = 2.2, Stroke = leftStroke, StrokeThickness = 1.35, Fill = fillA };
                Canvas.SetLeft(ra, 1.5);
                Canvas.SetTop(ra, 3.0);
                paneA.Children.Add(ra);
                Rectangle ba = new Rectangle { Width = 4.0, Height = 1.6, RadiusX = 0.8, RadiusY = 0.8, Fill = leftStroke };
                Canvas.SetLeft(ba, 3.3);
                Canvas.SetTop(ba, 5.4);
                paneA.Children.Add(ba);

                Canvas paneB = new Canvas { RenderTransform = _shiftB };
                Rectangle rb = new Rectangle { Width = 7.6, Height = 14.0, RadiusX = 2.2, RadiusY = 2.2, Stroke = rightStroke, StrokeThickness = 1.35, Fill = fillB };
                Canvas.SetLeft(rb, 10.9);
                Canvas.SetTop(rb, 3.0);
                paneB.Children.Add(rb);
                Rectangle bb = new Rectangle { Width = 4.0, Height = 1.6, RadiusX = 0.8, RadiusY = 0.8, Fill = rightStroke };
                Canvas.SetLeft(bb, 12.7);
                Canvas.SetTop(bb, 5.4);
                paneB.Children.Add(bb);

                Children.Add(paneA);
                Children.Add(paneB);
            }
            else
            {
                Canvas paneA = new Canvas { RenderTransform = _shiftA };
                Rectangle ra = new Rectangle { Width = 15.0, Height = 7.2, RadiusX = 2.0, RadiusY = 2.0, Stroke = leftStroke, StrokeThickness = 1.35, Fill = fillA };
                Canvas.SetLeft(ra, 2.5);
                Canvas.SetTop(ra, 2.0);
                paneA.Children.Add(ra);
                Rectangle ba = new Rectangle { Width = 4.6, Height = 1.5, RadiusX = 0.75, RadiusY = 0.75, Fill = leftStroke };
                Canvas.SetLeft(ba, 4.6);
                Canvas.SetTop(ba, 4.1);
                paneA.Children.Add(ba);

                Canvas paneB = new Canvas { RenderTransform = _shiftB };
                Rectangle rb = new Rectangle { Width = 15.0, Height = 7.2, RadiusX = 2.0, RadiusY = 2.0, Stroke = rightStroke, StrokeThickness = 1.35, Fill = fillB };
                Canvas.SetLeft(rb, 2.5);
                Canvas.SetTop(rb, 10.8);
                paneB.Children.Add(rb);
                Rectangle bb = new Rectangle { Width = 4.6, Height = 1.5, RadiusX = 0.75, RadiusY = 0.75, Fill = rightStroke };
                Canvas.SetLeft(bb, 4.6);
                Canvas.SetTop(bb, 12.9);
                paneB.Children.Add(bb);

                Children.Add(paneA);
                Children.Add(paneB);
            }
        }

        public void SetHovered(bool hovered)
        {
            double delta = hovered ? 1.8 : 0.0;
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            TimeSpan dur = TimeSpan.FromMilliseconds(180);
            if (!_vertical)
            {
                _shiftA.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-delta, dur) { EasingFunction = ease });
                _shiftB.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(delta, dur) { EasingFunction = ease });
            }
            else
            {
                _shiftA.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-delta, dur) { EasingFunction = ease });
                _shiftB.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(delta, dur) { EasingFunction = ease });
            }
        }
    }

    public class AnimatedFullscreenIcon : Viewbox
    {
        private readonly bool _isMax;
        private readonly TranslateTransform _tl = new TranslateTransform(0, 0);
        private readonly TranslateTransform _tr = new TranslateTransform(0, 0);
        private readonly TranslateTransform _bl = new TranslateTransform(0, 0);
        private readonly TranslateTransform _br = new TranslateTransform(0, 0);

        public AnimatedFullscreenIcon(bool isMax, UiPalette palette)
        {
            _isMax = isMax;
            Width = 20;
            Height = 20;
            Stretch = Stretch.Uniform;

            Canvas c = new Canvas { Width = 24, Height = 24, ClipToBounds = false };
            Color fgCol = isMax ? palette.Indicator.Color : palette.RailIcon.Color;
            SolidColorBrush stroke = new SolidColorBrush(fgCol);
            stroke.Freeze();

            double sw = 1.75;
            if (!isMax)
            {
                c.Children.Add(MkCorner("M 8 3 H 5 A 2 2 0 0 0 3 5 V 8", stroke, sw, _tl));
                c.Children.Add(MkCorner("M 16 3 H 19 A 2 2 0 0 1 21 5 V 8", stroke, sw, _tr));
                c.Children.Add(MkCorner("M 3 16 V 19 A 2 2 0 0 0 5 21 H 8", stroke, sw, _bl));
                c.Children.Add(MkCorner("M 21 16 V 19 A 2 2 0 0 1 19 21 H 16", stroke, sw, _br));
            }
            else
            {
                c.Children.Add(MkCorner("M 8 3 V 6 A 2 2 0 0 1 6 8 H 3", stroke, sw, _tl));
                c.Children.Add(MkCorner("M 16 3 V 6 A 2 2 0 0 0 18 8 H 21", stroke, sw, _tr));
                c.Children.Add(MkCorner("M 3 16 H 6 A 2 2 0 0 1 8 18 V 21", stroke, sw, _bl));
                c.Children.Add(MkCorner("M 21 16 H 18 A 2 2 0 0 0 16 18 V 21", stroke, sw, _br));
            }
            Child = c;
        }

        private Path MkCorner(string data, Brush stroke, double sw, Transform tf)
        {
            Path p = new Path();
            p.Data = Geometry.Parse(data);
            p.Stroke = stroke;
            p.StrokeThickness = sw;
            p.StrokeStartLineCap = PenLineCap.Round;
            p.StrokeEndLineCap = PenLineCap.Round;
            p.StrokeLineJoin = PenLineJoin.Round;
            p.RenderTransform = tf;
            return p;
        }

        public void SetHovered(bool hovered)
        {
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            TimeSpan dur = TimeSpan.FromMilliseconds(180);
            double d = hovered ? (_isMax ? -1.2 : 1.4) : 0.0;

            _tl.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-d, dur) { EasingFunction = ease });
            _tl.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-d, dur) { EasingFunction = ease });
            _tr.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(d, dur) { EasingFunction = ease });
            _tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-d, dur) { EasingFunction = ease });
            _bl.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-d, dur) { EasingFunction = ease });
            _bl.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(d, dur) { EasingFunction = ease });
            _br.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(d, dur) { EasingFunction = ease });
            _br.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(d, dur) { EasingFunction = ease });
        }
    }

    public class AnimatedGearIcon : Viewbox
    {
        private readonly RotateTransform _rot = new RotateTransform(0, 12, 12);

        public AnimatedGearIcon(Brush stroke)
        {
            Width = 20;
            Height = 20;
            Stretch = Stretch.Uniform;

            Canvas c = new Canvas { Width = 24, Height = 24, ClipToBounds = false };
            Canvas gear = new Canvas { Width = 24, Height = 24, RenderTransform = _rot };

            Path outer = new Path();
            outer.Data = Geometry.Parse(BuildGearPathDataStatic(12.0, 12.0, 6, 9.6, 7.2));
            outer.Stroke = stroke;
            outer.StrokeThickness = 1.65;
            outer.StrokeStartLineCap = PenLineCap.Round;
            outer.StrokeEndLineCap = PenLineCap.Round;
            outer.StrokeLineJoin = PenLineJoin.Round;
            gear.Children.Add(outer);

            Path inner = new Path();
            inner.Data = Geometry.Parse("M 15 12 A 3 3 0 1 1 9 12 A 3 3 0 1 1 15 12 Z");
            inner.Stroke = stroke;
            inner.StrokeThickness = 1.65;
            gear.Children.Add(inner);

            c.Children.Add(gear);
            Child = c;
        }

        private static string BuildGearPathDataStatic(double cx, double cy, int teeth, double rOuter, double rRoot)
        {
            double step = (Math.PI * 2.0) / teeth;
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            double halfTip = step * 0.16;
            double halfBase = step * 0.27;
            System.Globalization.CultureInfo inv = System.Globalization.CultureInfo.InvariantCulture;

            for (int i = 0; i < teeth; i++)
            {
                double ang = -Math.PI / 2.0 + i * step;
                double a1 = ang - halfBase;
                double a2 = ang - halfTip;
                double a3 = ang + halfTip;
                double a4 = ang + halfBase;

                double x1 = cx + Math.Cos(a1) * rRoot;
                double y1 = cy + Math.Sin(a1) * rRoot;
                double x2 = cx + Math.Cos(a2) * rOuter;
                double y2 = cy + Math.Sin(a2) * rOuter;
                double x3 = cx + Math.Cos(a3) * rOuter;
                double y3 = cy + Math.Sin(a3) * rOuter;
                double x4 = cx + Math.Cos(a4) * rRoot;
                double y4 = cy + Math.Sin(a4) * rRoot;

                if (i == 0)
                    sb.AppendFormat(inv, "M {0:0.##},{1:0.##} ", x1, y1);
                else
                    sb.AppendFormat(inv, "A {0:0.##},{0:0.##} 0 0 1 {1:0.##},{2:0.##} ", rRoot, x1, y1);

                sb.AppendFormat(inv, "L {0:0.##},{1:0.##} ", x2, y2);
                sb.AppendFormat(inv, "A {0:0.##},{0:0.##} 0 0 1 {1:0.##},{2:0.##} ", rOuter, x3, y3);
                sb.AppendFormat(inv, "L {0:0.##},{1:0.##} ", x4, y4);
            }
            sb.Append("Z");
            return sb.ToString();
        }

        public void SetHovered(bool hovered)
        {
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            DoubleAnimation anim = new DoubleAnimation(hovered ? 60.0 : 0.0, TimeSpan.FromMilliseconds(260));
            anim.EasingFunction = ease;
            _rot.BeginAnimation(RotateTransform.AngleProperty, anim);
        }
    }

    public class SplitModePopover : Window
    {
        private readonly Border _card;
        private readonly TranslateTransform _slide = new TranslateTransform(0, 8);
        private bool _closing;

        public event Action<bool> HoverChanged;

        public SplitModePopover(UiPalette palette, bool isSplitActive, bool isVerticalActive, Action<bool> onSelectVertical)
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            ResizeMode = ResizeMode.NoResize;
            FontFamily = UiFonts.Primary;
            UiFonts.ApplyTextOptions(this);

            _card = new Border();
            _card.Margin = new Thickness(10, 10, 10, 10);
            _card.Padding = new Thickness(6);
            _card.CornerRadius = new CornerRadius(14);
            _card.Background = palette.IsDark ? UiPalette.BrushA("#24262C", 0.94) : UiPalette.BrushA("#FFFFFF", 0.96);
            _card.BorderBrush = palette.DialogRimBrush;
            _card.BorderThickness = new Thickness(1);
            _card.Effect = palette.CreateShadow();
            _card.RenderTransform = _slide;
            _card.Opacity = 0.0;

            StackPanel row = new StackPanel();
            row.Orientation = Orientation.Horizontal;

            bool hActive = isSplitActive && !isVerticalActive;
            bool vActive = isSplitActive && isVerticalActive;

            Border leftBtn = CreateOption("左右", VectorIcons.SplitIcon(palette, hActive), hActive, palette, delegate()
            {
                if (onSelectVertical != null) onSelectVertical(false);
                SafeClose();
            });
            leftBtn.Margin = new Thickness(0, 0, 4, 0);
            row.Children.Add(leftBtn);

            Border topBtn = CreateOption("上下", VectorIcons.SplitIconVertical(palette, vActive), vActive, palette, delegate()
            {
                if (onSelectVertical != null) onSelectVertical(true);
                SafeClose();
            });
            row.Children.Add(topBtn);

            _card.Child = row;
            Content = _card;

            MouseEnter += delegate(object s, MouseEventArgs e)
            {
                Action<bool> h = HoverChanged;
                if (h != null) h(true);
            };
            MouseLeave += delegate(object s, MouseEventArgs e)
            {
                Action<bool> h = HoverChanged;
                if (h != null) h(false);
            };
            Loaded += delegate(object s, RoutedEventArgs e)
            {
                CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                _card.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(150)));
                _slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease });
            };
        }

        private Border CreateOption(string label, UIElement icon, bool active, UiPalette p, Action onClick)
        {
            Border b = new Border();
            b.Width = 80;
            b.Height = 64;
            b.CornerRadius = new CornerRadius(10);
            b.Cursor = Cursors.Hand;
            b.Background = active ? p.ActiveCardTint : Brushes.Transparent;
            b.BorderBrush = active ? p.Indicator : Brushes.Transparent;
            b.BorderThickness = new Thickness(active ? 1.2 : 0);

            StackPanel sp = new StackPanel();
            sp.VerticalAlignment = VerticalAlignment.Center;
            sp.HorizontalAlignment = HorizontalAlignment.Center;

            ContentControl ic = new ContentControl();
            ic.Content = icon;
            ic.Width = 20;
            ic.Height = 20;
            ic.HorizontalAlignment = HorizontalAlignment.Center;
            ic.Margin = new Thickness(0, 0, 0, 3);
            sp.Children.Add(ic);

            TextBlock tb = new TextBlock();
            tb.Text = label;
            tb.FontSize = 13.5;
            tb.FontWeight = active ? FontWeights.Medium : FontWeights.Normal;
            tb.Foreground = active ? p.Indicator : p.Ink;
            tb.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(tb);

            b.Child = sp;
            b.MouseEnter += delegate(object s, MouseEventArgs e)
            {
                if (!active) b.Background = p.Hover;
            };
            b.MouseLeave += delegate(object s, MouseEventArgs e)
            {
                if (!active) b.Background = Brushes.Transparent;
            };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (onClick != null) onClick();
                e.Handled = true;
            };
            return b;
        }

        public void PositionAboveAnchor(Rect anchorScreenDip)
        {
            double w = 196;
            double h = 96;
            Left = anchorScreenDip.Left + (anchorScreenDip.Width - w) / 2.0;
            Top = anchorScreenDip.Top - h + 6;
            Rect wa = SystemParameters.WorkArea;
            if (Left < wa.Left - 4) Left = wa.Left - 4;
            if (Left + w > wa.Right) Left = wa.Right - w;
            if (Top < wa.Top) Top = anchorScreenDip.Bottom - 6;
        }

        public void SafeClose()
        {
            if (_closing) return;
            _closing = true;
            try { Close(); } catch { }
        }
    }

    public class TrayAppItemView
    {
        public string AppId;
        public string Name;
        public string StatusText;
        public bool IsActive;
        public bool IsRunning;
        public bool IsRestarting;
        public AppWorkStatus WorkStatus;
        public bool IsWebView;
        public bool IsGeminiWidescreen;
        public bool WidescreenOn;
        public bool HasNativeTrayMenu;
        public string WebUrl;
        public ImageSource IconSource;
        public bool HasActiveDownload;
        public double DownloadProgress;
        public int UnreadCount;
        public bool DoNotDisturb;
    }

    public class TrayHoverCard : Window
    {
        private readonly Border _card;
        private readonly TranslateTransform _slide = new TranslateTransform(0, 8);
        private bool _closing;

        public event Action<bool> HoverChanged;

        public TrayHoverCard(
            List<TrayAppItemView> apps,
            UiPalette palette,
            Action<string> onSelectApp,
            Action<string> onRestartApp,
            Action<string> onQuitApp,
            Action<string, Point> onOpenAppFeatures,
            Action<string, Point> onRightClickApp,
            Action onShowMainWindow,
            Action onOpenSettings)
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            ResizeMode = ResizeMode.NoResize;
            FontFamily = UiFonts.Primary;
            UiFonts.ApplyTextOptions(this);

            _card = new Border();
            _card.Margin = new Thickness(12);
            _card.Width = 336;
            _card.Padding = new Thickness(10, 10, 10, 8);
            _card.CornerRadius = new CornerRadius(14);
            _card.Background = palette.IsDark ? UiPalette.BrushA("#24262C", 0.96) : UiPalette.BrushA("#FFFFFF", 0.98);
            _card.BorderBrush = palette.DialogRimBrush;
            _card.BorderThickness = new Thickness(1);
            _card.Effect = palette.CreateShadow();
            _card.RenderTransform = _slide;
            _card.Opacity = 0.0;

            StackPanel root = new StackPanel();

            DockPanel header = new DockPanel();
            header.Margin = new Thickness(4, 0, 4, 8);

            Border countBadge = new Border();
            countBadge.Background = palette.ActiveCardTint;
            countBadge.CornerRadius = new CornerRadius(8);
            countBadge.Padding = new Thickness(7, 2, 7, 2);
            countBadge.VerticalAlignment = VerticalAlignment.Center;
            TextBlock cbTxt = new TextBlock();
            cbTxt.Text = string.Format("已整合 {0} 项", apps.Count);
            cbTxt.FontSize = 12.5;
            cbTxt.FontWeight = FontWeights.Medium;
            cbTxt.Foreground = palette.Indicator;
            countBadge.Child = cbTxt;
            DockPanel.SetDock(countBadge, Dock.Right);
            header.Children.Add(countBadge);

            TextBlock title = new TextBlock();
            title.Text = "引力核 · 快捷控制";
            title.FontSize = 15;
            title.FontWeight = FontWeights.Medium;
            title.Foreground = palette.Ink;
            title.VerticalAlignment = VerticalAlignment.Center;
            header.Children.Add(title);

            root.Children.Add(header);

            Border sep = new Border();
            sep.Height = 1;
            sep.Background = palette.Divider;
            sep.Margin = new Thickness(2, 0, 2, 6);
            root.Children.Add(sep);

            for (int i = 0; i < apps.Count; i++)
            {
                TrayAppItemView item = apps[i];
                Border row = new Border();
                row.CornerRadius = new CornerRadius(10);
                row.Padding = new Thickness(8, 6, 6, 6);
                row.Margin = new Thickness(0, 1, 0, 1);
                row.Background = item.IsActive ? palette.RailHover : Brushes.Transparent;
                row.Cursor = Cursors.Hand;

                DockPanel dp = new DockPanel();

                // Inline action buttons on right
                StackPanel actions = new StackPanel();
                actions.Orientation = Orientation.Horizontal;
                actions.VerticalAlignment = VerticalAlignment.Center;
                actions.Margin = new Thickness(6, 0, 0, 0);

                string capturedId = item.AppId;
                bool capRunning = item.IsRunning;
                bool capWeb = item.IsWebView;

                string restartTip = item.IsWebView
                    ? "重启网页容器"
                    : (item.IsRunning ? "软件内重启" : "启动应用");
                Button restartBtn = CreateActionIconButton(
                    VectorIcons.RestartIcon(item.IsRestarting ? palette.Warning : palette.RailIcon, 13),
                    restartTip,
                    palette.Hover);
                restartBtn.IsEnabled = !item.IsRestarting;
                restartBtn.Click += delegate(object s, RoutedEventArgs e)
                {
                    e.Handled = true;
                    SafeClose();
                    if (!capWeb && !capRunning)
                    {
                        if (onSelectApp != null) onSelectApp(capturedId);
                    }
                    else
                    {
                        if (onRestartApp != null) onRestartApp(capturedId);
                    }
                };
                restartBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
                actions.Children.Add(restartBtn);

                string featTip = item.IsWebView
                    ? "网页功能（刷新 / 宽屏 / 浏览器打开）"
                    : (item.HasNativeTrayMenu ? "打开软件自带托盘菜单" : "更多功能");
                Button featBtn = CreateActionIconButton(
                    VectorIcons.MoreDotsIcon(item.HasNativeTrayMenu ? palette.Accent : palette.RailIcon, 13),
                    featTip,
                    palette.Hover);
                featBtn.Click += delegate(object s, RoutedEventArgs e)
                {
                    e.Handled = true;
                    Point pt = PointToScreen(new Point(ActualWidth / 2.0, ActualHeight / 2.0));
                    try
                    {
                        pt = featBtn.PointToScreen(new Point(featBtn.ActualWidth / 2.0, featBtn.ActualHeight));
                    }
                    catch { }
                    SafeClose();
                    if (onOpenAppFeatures != null) onOpenAppFeatures(capturedId, pt);
                };
                featBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
                actions.Children.Add(featBtn);

                if (item.IsRunning)
                {
                    Button quitBtn = CreateActionIconButton(
                        VectorIcons.PowerQuitIcon(palette.Danger, 13),
                        item.IsWebView ? "退出网页容器" : "退出软件",
                        palette.Hover);
                    quitBtn.Click += delegate(object s, RoutedEventArgs e)
                    {
                        e.Handled = true;
                        SafeClose();
                        if (onQuitApp != null) onQuitApp(capturedId);
                    };
                    quitBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
                    actions.Children.Add(quitBtn);
                }

                DockPanel.SetDock(actions, Dock.Right);
                dp.Children.Add(actions);

                // Left avatar disc with dual-badge status indicator
                AppAvatarBadge iconHost = new AppAvatarBadge(32, 28, 17, 8.5, 1.4, palette.CardBadgeStroke);
                iconHost.UseExternalSelectionRing = false;
                iconHost.Margin = new Thickness(0, 0, 10, 0);
                iconHost.VerticalAlignment = VerticalAlignment.Center;
                iconHost.SetContent(item.IconSource, item.IsWebView, item.IsGeminiWidescreen, item.Name, palette);
                iconHost.UpdateState(item.IsRunning, item.WorkStatus, item.IsActive, palette, palette.CardBadgeStroke, false);
                iconHost.UpdateBrowserBadges(
                    item.HasActiveDownload,
                    item.DownloadProgress,
                    item.UnreadCount,
                    item.DoNotDisturb,
                    palette.CardBadgeStroke);

                DockPanel.SetDock(iconHost, Dock.Left);
                dp.Children.Add(iconHost);

                StackPanel textSp = new StackPanel();
                textSp.VerticalAlignment = VerticalAlignment.Center;
                TextBlock nameTb = new TextBlock();
                nameTb.Text = item.Name;
                nameTb.FontSize = 14.5;
                nameTb.FontWeight = item.IsActive ? FontWeights.Medium : FontWeights.Medium;
                nameTb.Foreground = palette.Ink;
                nameTb.TextTrimming = TextTrimming.CharacterEllipsis;
                textSp.Children.Add(nameTb);

                TextBlock subTb = new TextBlock();
                subTb.Text = item.StatusText;
                subTb.FontSize = 12.5;
                subTb.Foreground = palette.Minor;
                subTb.TextTrimming = TextTrimming.CharacterEllipsis;
                textSp.Children.Add(subTb);
                dp.Children.Add(textSp);

                row.Child = dp;

                bool capActive = item.IsActive;
                row.MouseEnter += delegate(object s, MouseEventArgs e)
                {
                    if (!capActive) row.Background = palette.Hover;
                };
                row.MouseLeave += delegate(object s, MouseEventArgs e)
                {
                    if (!capActive) row.Background = Brushes.Transparent;
                };
                row.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    SafeClose();
                    if (onSelectApp != null) onSelectApp(capturedId);
                    e.Handled = true;
                };
                row.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    Point pt = PointToScreen(e.GetPosition(this));
                    SafeClose();
                    if (onRightClickApp != null) onRightClickApp(capturedId, pt);
                    e.Handled = true;
                };
                root.Children.Add(row);
            }

            // Footer quick actions strip
            Border botSep = new Border();
            botSep.Height = 1;
            botSep.Background = palette.Divider;
            botSep.Margin = new Thickness(2, 6, 2, 4);
            root.Children.Add(botSep);

            DockPanel footer = new DockPanel();
            footer.Margin = new Thickness(2, 0, 2, 0);

            Button mainBtn = UiFactory.LinkPillButton("显示主窗口", palette);
            mainBtn.Height = 28;
            mainBtn.FontSize = 14;
            mainBtn.Padding = new Thickness(10, 4, 10, 4);
            mainBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                SafeClose();
                if (onShowMainWindow != null) onShowMainWindow();
            };
            DockPanel.SetDock(mainBtn, Dock.Left);
            footer.Children.Add(mainBtn);

            Button setBtn = UiFactory.LinkPillButton("设置", palette);
            setBtn.Height = 28;
            setBtn.FontSize = 14;
            setBtn.Padding = new Thickness(10, 4, 10, 4);
            setBtn.HorizontalAlignment = HorizontalAlignment.Right;
            setBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                SafeClose();
                if (onOpenSettings != null) onOpenSettings();
            };
            DockPanel.SetDock(setBtn, Dock.Right);
            footer.Children.Add(setBtn);

            root.Children.Add(footer);

            _card.Child = root;
            Content = _card;

            MouseEnter += delegate(object s, MouseEventArgs e)
            {
                Action<bool> h = HoverChanged;
                if (h != null) h(true);
            };
            MouseLeave += delegate(object s, MouseEventArgs e)
            {
                Action<bool> h = HoverChanged;
                if (h != null) h(false);
            };
            Loaded += delegate(object s, RoutedEventArgs e)
            {
                CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                _card.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(140)));
                _slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
            };
        }

        private static Button CreateActionIconButton(UIElement icon, string tooltip, Brush hoverBg)
        {
            Button btn = new Button();
            btn.Width = 24;
            btn.Height = 24;
            btn.Margin = new Thickness(1, 0, 1, 0);
            btn.Background = Brushes.Transparent;
            btn.BorderThickness = new Thickness(0);
            btn.Cursor = Cursors.Hand;
            btn.ToolTip = tooltip;
            btn.Content = icon;
            btn.HorizontalContentAlignment = HorizontalAlignment.Center;
            btn.VerticalContentAlignment = VerticalAlignment.Center;
            btn.Template = UiFactory.PillButtonTemplate(12, hoverBg);
            return btn;
        }

        public void PositionNearAnchorPx(RectPx anchorPx)
        {
            double dpiScale = 1.0;
            try
            {
                IntPtr trayHwnd = NativeMethods.FindWindow("Shell_TrayWnd", null);
                uint dpi = NativeMethods.GetDpiForWindow(trayHwnd);
                if (dpi >= 72 && dpi <= 480) dpiScale = dpi / 96.0;
            }
            catch { }

            Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double cardW = DesiredSize.Width > 0 ? DesiredSize.Width : 328;
            double cardH = DesiredSize.Height > 0 ? DesiredSize.Height : 200;

            double ax = (anchorPx.Left + anchorPx.Right) / 2.0 / dpiScale;
            double topY = anchorPx.Top / dpiScale;

            Left = ax - cardW / 2.0;
            Top = topY - cardH + 6;

            RectPx waPx = NativeMethods.GetMonitorWorkArea(anchorPx);
            double waLeft = waPx.Left / dpiScale;
            double waTop = waPx.Top / dpiScale;
            double waRight = waPx.Right / dpiScale;
            double waBottom = waPx.Bottom / dpiScale;

            if (Left + cardW > waRight) Left = waRight - cardW;
            if (Left < waLeft) Left = waLeft;
            if (Top < waTop) Top = anchorPx.Bottom / dpiScale - 4;
            if (Top + cardH > waBottom) Top = waBottom - cardH;
        }

        public void SafeClose()
        {
            if (_closing) return;
            _closing = true;
            try { Close(); } catch { }
        }
    }
}
