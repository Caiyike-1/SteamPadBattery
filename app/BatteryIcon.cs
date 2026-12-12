using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace SteamPadBattery.App;

/// <summary>
/// 动态托盘图标：电池轮廓 + 中央电量数字。
/// 颜色：正常白、充电/充满绿、&lt;20% 橙、&lt;10% 红、无数据灰。
/// 返回的 HICON 由调用方持有，替换时用 <see cref="Native.DestroyIcon"/> 销毁旧的。
/// </summary>
internal static class BatteryIcon
{
    private static readonly Color Normal = Color.FromArgb(0xF2, 0xF2, 0xF7);
    private static readonly Color Charging = Color.FromArgb(0x34, 0xC7, 0x59);
    private static readonly Color Warn20 = Color.FromArgb(0xFF, 0x9F, 0x0A); // 橙
    private static readonly Color Warn10 = Color.FromArgb(0xFF, 0x3B, 0x30); // 红
    private static readonly Color NoData = Color.FromArgb(0x8E, 0x8E, 0x93); // 灰

    public static IntPtr CreateHandle(BatterySnapshot s)
    {
        Color color = PickColor(s, out string text);

        using var bmp = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            // 电池主体（圆角矩形轮廓）
            using (var path = RoundedRect(new RectangleF(2.5f, 9.5f, 23f, 13f), 3f))
            using (var pen = new Pen(color, 2f))
                g.DrawPath(pen, path);

            // 正极凸点
            using (var nub = new SolidBrush(color))
                g.FillRectangle(nub, 26f, 13f, 4f, 6f);

            // 电量填充条（半透明，垫在数字下面）
            if (s.HasPadData && s.Percent >= 0)
            {
                float innerX = 5f, innerY = 12f, innerW = 18f, innerH = 8f;
                float fillW = innerW * s.Percent / 100f;
                if (fillW > 0.5f)
                {
                    using var fill = new SolidBrush(Color.FromArgb(90, color));
                    g.FillRectangle(fill, innerX, innerY, fillW, innerH);
                }
            }

            // 中央电量数字（自动缩小以放进电池内）
            using var format = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap,
            };
            var bodyInner = new RectangleF(2.5f, 9.5f, 23f, 13f);
            float fontSize = 8.5f;
            Font font = new("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Point);
            while (fontSize > 6f &&
                   TextRenderer.MeasureText(text, font, Size.Empty,
                       TextFormatFlags.NoPadding).Width > bodyInner.Width - 2f)
            {
                font.Dispose();
                fontSize -= 0.5f;
                font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Point);
            }
            using (font)
            using (var textBrush = new SolidBrush(color))
                g.DrawString(text, font, textBrush, bodyInner, format);
        }

        return bmp.GetHicon();
    }

    private static Color PickColor(BatterySnapshot s, out string text)
    {
        if (!s.HasPadData)
        {
            text = "--";
            return NoData;
        }
        text = s.Percent.ToString();
        if (s.Percent < 10) return Warn10;
        if (s.Percent < 20) return Warn20;
        return s.Charge is ChargeState.Charging or ChargeState.Full ? Charging : Normal;
    }

    private static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        float d = radius * 2f;
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}