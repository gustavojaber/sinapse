using System.Text.Json;
using Microsoft.Toolkit.Uwp.Notifications;
using Windows.UI.Notifications;

namespace Sinapse;

/// Notificações do Windows. Os lembretes ficam agendados no sistema e aparecem com o app fechado.
static class Avisos
{
    const string Grupo = "tasks";

    public static void Agendar(JsonElement itens)
    {
        try
        {
            var avisador = ToastNotificationManagerCompat.CreateToastNotifier();
            foreach (var antigo in avisador.GetScheduledToastNotifications())
                if (antigo.Group == Grupo) avisador.RemoveFromSchedule(antigo);

            var agendados = 0;
            foreach (var item in itens.EnumerateArray())
            {
                var id = Texto(item, "id");
                if (id == "" || !item.TryGetProperty("at", out var at) || !at.TryGetDouble(out var ms)) continue;
                var quando = DateTimeOffset.FromUnixTimeMilliseconds((long)ms).ToLocalTime();
                if (quando <= DateTimeOffset.Now.AddSeconds(1)) continue;

                var xml = new ToastContentBuilder()
                    .AddArgument("id", id)
                    .AddText(Texto(item, "title", "Task"))
                    .AddText(Texto(item, "body"))
                    .AddButton(new ToastButton().SetContent("Concluir").AddArgument("acao", "concluir").SetBackgroundActivation())
                    .AddButton(new ToastButton().SetContent("Abrir").AddArgument("acao", "abrir"))
                    .GetToastContent().GetXml();

                // Cada aviso tem a sua chave (na hora, 15 min antes, resumo do dia)
                var chave = Texto(item, "key", id);
                avisador.AddToSchedule(new ScheduledToastNotification(xml, quando)
                {
                    Group = Grupo,
                    Tag = chave.Length > 64 ? chave[..64] : chave
                });
                agendados++;
            }
            Dados.Registrar($"{agendados} lembrete(s) agendado(s)");
        }
        catch (Exception e) { Dados.Registrar($"falha ao agendar: {e.Message}"); }
    }

    public static void Agora(string titulo, string texto)
    {
        try
        {
            new ToastContentBuilder().AddText(titulo).AddText(texto).Show();
            Dados.Registrar("aviso enviado");
        }
        catch (Exception e) { Dados.Registrar($"falha ao avisar: {e.Message}"); }
    }

    public static bool Ligados
    {
        get
        {
            // Antes do primeiro aviso o Windows ainda não conhece o app e a consulta pode falhar
            try { return ToastNotificationManagerCompat.CreateToastNotifier().Setting == NotificationSetting.Enabled; }
            catch { return true; }
        }
    }

    public static string Texto(JsonElement item, string nome, string padrao = "") =>
        item.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : padrao;
}
