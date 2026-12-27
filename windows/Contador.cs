using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace Sinapse;

/// Número de pendências sobre o ícone na barra de tarefas (como o selo do Dock no Mac).
static class Contador
{
    [ComImport, Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ITaskbarList3
    {
        void HrInit();
        void AddTab(IntPtr h);
        void DeleteTab(IntPtr h);
        void ActivateTab(IntPtr h);
        void SetActiveAlt(IntPtr h);
        void MarkFullscreenWindow(IntPtr h, bool cheia);
        void SetProgressValue(IntPtr h, ulong feito, ulong total);
        void SetProgressState(IntPtr h, int estado);
        void RegisterTab(IntPtr aba, IntPtr h);
        void UnregisterTab(IntPtr aba);
        void SetTabOrder(IntPtr aba, IntPtr antes);
        void SetTabActive(IntPtr aba, IntPtr h, uint reservado);
        void ThumbBarAddButtons(IntPtr h, uint n, IntPtr botoes);
        void ThumbBarUpdateButtons(IntPtr h, uint n, IntPtr botoes);
        void ThumbBarSetImageList(IntPtr h, IntPtr lista);
        void SetOverlayIcon(IntPtr h, IntPtr icone, [MarshalAs(UnmanagedType.LPWStr)] string? descricao);
    }

    [ComImport, Guid("56fdf344-fd6d-11d0-958a-006097c9a090")]
    class TaskbarList { }

    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icone);

    static ITaskbarList3? barra;

    public static void Mostrar(IntPtr janela, int n)
    {
        var icone = IntPtr.Zero;
        try
        {
            if (barra == null) { barra = (ITaskbarList3)new TaskbarList(); barra.HrInit(); }
            if (n > 0) icone = Desenhar(n > 99 ? "99" : n.ToString());
            barra.SetOverlayIcon(janela, icone, n > 0 ? $"{n} para hoje ou atrasadas" : null);
        }
        catch (Exception e) { Dados.Registrar($"falha no contador: {e.Message}"); }
        finally { if (icone != IntPtr.Zero) DestroyIcon(icone); } // o Windows guarda a própria cópia
    }

    static IntPtr Desenhar(string texto)
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var fundo = new SolidBrush(Color.FromArgb(232, 58, 48));
        g.FillEllipse(fundo, 0, 0, 31, 31);
        using var fonte = new Font("Segoe UI", texto.Length > 1 ? 17 : 21, FontStyle.Bold, GraphicsUnit.Pixel);
        using var centro = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        g.DrawString(texto, fonte, Brushes.White, new RectangleF(-4, 0, 40, 32), centro);
        return bmp.GetHicon();
    }
}
