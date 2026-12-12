using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace SteamPadBattery.App;

/// <summary>
/// 动态托盘图标：全幅电量数字。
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

            // 托盘空间有限，数字优先使用整个图标范围。
            using var glyphs = new GraphicsPath();
            using var family = new FontFamily("Segoe UI");
            glyphs.AddString(text, family, (int)FontStyle.Bold, 32, PointF.Empty, StringFormat.GenericTypographic);
            var box = glyphs.GetBounds();
            float scale = Math.Min(30f / box.Width, 24f / box.Height);
            using var transform = new Matrix(scale, 0, 0, scale,
                16 - (box.X + box.Width / 2) * scale, 16 - (box.Y + box.Height / 2) * scale);
            glyphs.Transform(transform);
            using var brush = new SolidBrush(color);
            g.FillPath(brush, glyphs);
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

}
