using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace PineShell.Viewer;

/// <summary>サーバの状態を示すトレイアイコンを作ります。</summary>
public static class TrayImages
{
    // 32x32の座標で描き、必要な大きさへ拡大、縮小します。
    private const float DesignSize = 32F;

    /// <summary>状態に合うアイコンを作ります。色だけに頼らず、右下の印の形でも見分けられるようにします。</summary>
    public static Icon Create(ServerStateKind kind, Size size)
    {
        using var bitmap = new Bitmap(size.Width, size.Height);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.ScaleTransform(size.Width / DesignSize, size.Height / DesignSize);
            DrawTerminal(graphics, kind);
            DrawMark(graphics, kind);
        }

        var handle = bitmap.GetHicon();
        try
        {
            using var icon = Icon.FromHandle(handle);
            return (Icon)icon.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    private static void DrawTerminal(Graphics graphics, ServerStateKind kind)
    {
        var active = kind is ServerStateKind.Running or ServerStateKind.Paused;
        using var background = new SolidBrush(active ? Color.FromArgb(0, 90, 158) : Color.FromArgb(110, 110, 110));
        using var prompt = new Pen(Color.White, 4F) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        graphics.FillRectangle(background, 0F, 2F, 32F, 28F);
        graphics.DrawLines(prompt, [new PointF(6F, 9F), new PointF(13F, 15F), new PointF(6F, 21F)]);
    }

    private static void DrawMark(Graphics graphics, ServerStateKind kind)
    {
        var color = kind switch
        {
            ServerStateKind.Running => Color.FromArgb(16, 160, 60),
            ServerStateKind.Paused => Color.FromArgb(255, 185, 0),
            ServerStateKind.Stopped => Color.FromArgb(200, 40, 40),
            _ => Color.FromArgb(70, 70, 70),
        };
        using var mark = new SolidBrush(color);
        graphics.FillEllipse(Brushes.White, 14F, 14F, 18F, 18F);
        graphics.FillEllipse(mark, 15F, 15F, 16F, 16F);
        switch (kind)
        {
            case ServerStateKind.Running:
                graphics.FillPolygon(Brushes.White, [new PointF(20.5F, 18.5F), new PointF(28F, 23F), new PointF(20.5F, 27.5F)]);
                break;
            case ServerStateKind.Paused:
                graphics.FillRectangle(Brushes.Black, 19.5F, 19F, 2.5F, 8F);
                graphics.FillRectangle(Brushes.Black, 24F, 19F, 2.5F, 8F);
                break;
            case ServerStateKind.Stopped:
                graphics.FillRectangle(Brushes.White, 19.5F, 19.5F, 7F, 7F);
                break;
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);
}
