// Sinapse — casca nativa para Windows (equivalente ao main.swift do Mac)

using System.Runtime.InteropServices;
using Microsoft.Toolkit.Uwp.Notifications;

namespace Sinapse;

static class Program
{
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);

    [STAThread]
    static void Main(string[] args)
    {
        // Usado pelo desinstalador: apaga lembretes agendados e o registro das notificações
        if (args.Contains("--desinstalar"))
        {
            try { ToastNotificationManagerCompat.Uninstall(); } catch { }
            return;
        }

        // Uma janela só: abrir de novo traz a que já existe para a frente
        using var mostrar = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Sinapse.Mostrar");
        using var unico = new Mutex(true, @"Local\Sinapse.Aberto", out var primeiro);
        if (!primeiro)
        {
            AllowSetForegroundWindow(-1);
            mostrar.Set();
            return;
        }

        ApplicationConfiguration.Initialize();
        var janela = new Janela();

        // Clique numa notificação (com o app fechado, o Windows abre o Sinapse e entrega o clique aqui)
        ToastNotificationManagerCompat.OnActivated += e => janela.CliqueNaNotificacao(e.Argument);

        _ = janela.Handle; // garante o handle antes de qualquer BeginInvoke
        var espera = ThreadPool.RegisterWaitForSingleObject(mostrar, (_, _) => janela.TrazerParaFrente(), null, -1, false);
        Application.Run(janela);
        espera.Unregister(null);
    }
}
