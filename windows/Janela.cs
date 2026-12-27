using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Toolkit.Uwp.Notifications;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Sinapse;

/// Janela do app: abre o sinapse.html no WebView2 e atende às mensagens da página.
sealed class Janela : Form
{
    const string Host = "sinapse.example"; // endereço interno; nada sai para a internet
    const string LinkWebView2 = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";

    // A página fala com o app pela mesma ponte usada no Mac
    const string Ponte = """
        window.webkit = {messageHandlers: {sinapse: {postMessage: m => window.chrome.webview.postMessage(m)}}};
        """;

    [DllImport("user32.dll")] static extern IntPtr GetSystemMenu(IntPtr janela, bool restaurar);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool AppendMenu(IntPtr menu, uint tipo, nuint id, string? texto);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string nome);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr janela, int atributo, ref int valor, int tamanho);

    static readonly int BotaoCriado = RegisterWindowMessage("TaskbarButtonCreated");

    readonly WebView2 web = new() { Dock = DockStyle.Fill };
    readonly List<string> pendentes = [];
    readonly (string Nome, Action Acao)[] comandos;
    string? scriptInicial;
    bool paginaPronta, podeFechar, avisouErro;
    int contador;
    TaskCompletionSource? descarga;
    (FormBorderStyle Borda, FormWindowState Estado)? antesDaTelaCheia;

    record Posicao(int X, int Y, int Largura, int Altura, bool Maximizada);

    public Janela()
    {
        comandos =
        [
            ("Recarregar", () => _ = Carregar()),
            ("Mostrar a pasta de dados", MostrarDados),
            ("Enviar notificação de teste", TestarNotificacao),
            ("Atualizar com um novo arquivo…", AtualizarPagina),
            ("Voltar à versão original", VoltarAoOriginal),
        ];
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Sinapse";
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        MinimumSize = new Size(420, 560);
        ClientSize = new Size(1280, 820);
        StartPosition = FormStartPosition.CenterScreen;
        RestaurarPosicao();
        Controls.Add(web);
        web.KeyDown += Atalhos;
    }

    // MARK: Início

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Comandos também no menu da barra de título: funcionam mesmo se uma página nova não abrir
        var menu = GetSystemMenu(Handle, false);
        AppendMenu(menu, 0x800, 0, null);
        for (var i = 0; i < comandos.Length; i++) AppendMenu(menu, 0, (nuint)(0x100 + i * 0x10), comandos[i].Nome);
    }

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        CaberNaTela();
        try
        {
            var ambiente = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Dados.PastaLocal, "WebView2"));
            await web.EnsureCoreWebView2Async(ambiente);
            var s = web.CoreWebView2.Settings;
            s.AreBrowserAcceleratorKeysEnabled = false; // Ctrl+1, Ctrl+D, Ctrl+0… são atalhos do Sinapse
            s.IsZoomControlEnabled = false;
            s.IsPinchZoomEnabled = false;
            s.IsStatusBarEnabled = false;
            s.AreDevToolsEnabled = false;
            web.CoreWebView2.WebMessageReceived += Mensagem;
            web.CoreWebView2.NavigationStarting += (_, n) => { if (!DoSinapse(n.Uri)) { n.Cancel = true; AbrirFora(n.Uri); } };
            web.CoreWebView2.NewWindowRequested += (_, n) => { n.Handled = true; AbrirFora(n.Uri); };
            web.CoreWebView2.NavigationCompleted += (_, n) => { if (n.IsSuccess) PaginaAberta(); };
            await Carregar();
        }
        catch (WebView2RuntimeNotFoundException)
        {
            if (MessageBox.Show(this, "O Sinapse precisa do Microsoft Edge WebView2, que não está neste computador.\n\nAbrir a página de download da Microsoft?",
                    "Sinapse", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes) AbrirFora(LinkWebView2);
            podeFechar = true;
            Close();
        }
        catch (Exception erro)
        {
            if (IsDisposed) return;
            MessageBox.Show(this, erro.Message, "Não foi possível abrir o Sinapse", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    static bool DoSinapse(string uri) => Uri.TryCreate(uri, UriKind.Absolute, out var u) && u.Scheme == "https" && u.Host == Host;

    static void AbrirFora(string uri)
    {
        if (Uri.TryCreate(uri, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" or "mailto") Abrir(u!.AbsoluteUri);
    }

    static void Abrir(string alvo, string argumentos = "")
    {
        try { Process.Start(new ProcessStartInfo(alvo, argumentos) { UseShellExecute = true })?.Dispose(); } catch { }
    }

    // MARK: Página

    /// Abre a página com os dados salvos.
    async Task Carregar()
    {
        var core = web.CoreWebView2;
        if (core == null) return;
        await Descarregar();
        paginaPronta = false;
        if (scriptInicial != null) core.RemoveScriptToExecuteOnDocumentCreated(scriptInicial);
        scriptInicial = await core.AddScriptToExecuteOnDocumentCreatedAsync(
            Ponte + $"window.SINAPSE_BOOT = {{data: {Dados.Ler()}, nativo: '1.0', plataforma: 'windows'}};");
        core.SetVirtualHostNameToFolderMapping(Host, Dados.PastaDaPagina(), CoreWebView2HostResourceAccessKind.DenyCors);
        core.Navigate($"https://{Host}/sinapse.html?v={DateTime.Now.Ticks}"); // evita uma cópia antiga do cache
    }

    void PaginaAberta()
    {
        paginaPronta = true;
        foreach (var js in pendentes) _ = web.CoreWebView2.ExecuteScriptAsync(js);
        pendentes.Clear();
    }

    void Rodar(string js)
    {
        if (paginaPronta) _ = web.CoreWebView2.ExecuteScriptAsync(js);
        else pendentes.Add(js);
    }

    /// Pede para a página salvar o que falta e espera a resposta (no máximo 2 s).
    async Task Descarregar()
    {
        if (!paginaPronta) return;
        descarga = new TaskCompletionSource();
        try
        {
            _ = web.CoreWebView2.ExecuteScriptAsync(
                "window.dispatchEvent(new Event('pagehide')); window.chrome.webview.postMessage({type: 'flushed'});");
            await Task.WhenAny(descarga.Task, Task.Delay(2000));
        }
        catch { }
        descarga = null;
    }

    // MARK: Mensagens vindas do Sinapse

    void Mensagem(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!DoSinapse(e.Source)) return;
        using var doc = JsonDocument.Parse(e.WebMessageAsJson);
        var m = doc.RootElement;
        if (m.ValueKind != JsonValueKind.Object) return;
        switch (Avisos.Texto(m, "type"))
        {
            case "save": Salvar(Avisos.Texto(m, "json")); break;
            case "schedule": if (m.TryGetProperty("items", out var itens) && itens.ValueKind == JsonValueKind.Array) Avisos.Agendar(itens); break;
            case "badge":
                contador = m.TryGetProperty("count", out var n) && n.TryGetInt32(out var v) ? v : 0;
                Contador.Mostrar(Handle, contador);
                break;
            case "theme": Aparencia(m.TryGetProperty("dark", out var d) && d.ValueKind == JsonValueKind.True); break;
            case "notifyNow": Avisos.Agora(Avisos.Texto(m, "title", "Sinapse"), Avisos.Texto(m, "body")); break;
            case "revealBackups": Abrir("explorer.exe", $"\"{Dados.Backups}\""); break;
            case "flushed": descarga?.TrySetResult(); break;
            // Diálogos abrem depois que este evento termina: o WebView2 não aceita janelas modais aqui dentro
            case "saveFile":
                var nome = Avisos.Texto(m, "name", "sinapse");
                var b64 = Avisos.Texto(m, "b64");
                BeginInvoke(() => SalvarComo(nome, b64));
                break;
            case "showData": BeginInvoke(MostrarDados); break;
            case "testNotification": BeginInvoke(TestarNotificacao); break;
            case "updateHtml": BeginInvoke(AtualizarPagina); break;
            case "resetHtml": BeginInvoke(VoltarAoOriginal); break;
        }
    }

    void Salvar(string json)
    {
        if (json == "") return;
        try { Dados.Salvar(json); avisouErro = false; }
        catch (Exception e)
        {
            if (avisouErro) return;
            avisouErro = true;
            BeginInvoke(() => MessageBox.Show(this, e.Message, "Não foi possível salvar suas tasks", MessageBoxButtons.OK, MessageBoxIcon.Warning));
        }
    }

    void SalvarComo(string nome, string b64)
    {
        var ext = Path.GetExtension(nome).TrimStart('.');
        using var d = new SaveFileDialog { FileName = nome, DefaultExt = ext, Filter = ext == "" ? "Todos os arquivos|*.*" : $"Arquivo {ext.ToUpperInvariant()}|*.{ext}|Todos os arquivos|*.*" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        try { File.WriteAllBytes(d.FileName, Convert.FromBase64String(b64)); }
        catch (Exception e) { MessageBox.Show(this, e.Message, "Não foi possível salvar o arquivo", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    // A barra de título acompanha a aparência escolhida no Sinapse
    void Aparencia(bool escuro)
    {
        var cor = escuro ? Color.FromArgb(34, 34, 37) : Color.FromArgb(247, 247, 248);
        BackColor = cor;
        web.DefaultBackgroundColor = cor;
        int modo = escuro ? 1 : 0, rgb = ColorTranslator.ToWin32(cor);
        DwmSetWindowAttribute(Handle, 20, ref modo, sizeof(int)); // modo escuro
        DwmSetWindowAttribute(Handle, 35, ref rgb, sizeof(int));  // cor da barra (Windows 11)
    }

    // MARK: Comandos

    void MostrarDados() =>
        Abrir("explorer.exe", File.Exists(Dados.Arquivo) ? $"/select,\"{Dados.Arquivo}\"" : $"\"{Dados.Pasta}\"");

    void TestarNotificacao()
    {
        if (Avisos.Ligados) Avisos.Agora("O Sinapse consegue te avisar", "É assim que os lembretes das suas tasks vão aparecer.");
        else if (MessageBox.Show(this, "As notificações do Sinapse estão desligadas.\n\nAbrir as Configurações do Windows?", "Sinapse",
                     MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes) Abrir("ms-settings:notifications");
    }

    void AtualizarPagina()
    {
        using var d = new OpenFileDialog { Title = "Escolha o novo arquivo sinapse.html", Filter = "Página do Sinapse|*.html;*.htm" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        try { Dados.TrocarPagina(d.FileName); _ = Carregar(); }
        catch (Exception e) { MessageBox.Show(this, e.Message, "Não foi possível atualizar", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    void VoltarAoOriginal()
    {
        try { Dados.VoltarAPaginaOriginal(); _ = Carregar(); }
        catch (Exception e) { MessageBox.Show(this, e.Message, "Não foi possível voltar", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    void Atalhos(object? sender, KeyEventArgs e)
    {
        if (e.KeyData is Keys.F5 or (Keys.Control | Keys.R)) { e.Handled = true; _ = Carregar(); }
        else if (e.KeyData == Keys.F11) { e.Handled = true; TelaCheia(); }
    }

    void TelaCheia()
    {
        if (antesDaTelaCheia is { } antes)
        {
            FormBorderStyle = antes.Borda;
            WindowState = antes.Estado;
            antesDaTelaCheia = null;
            return;
        }
        antesDaTelaCheia = (FormBorderStyle, WindowState);
        WindowState = FormWindowState.Normal; // sem isto, uma janela maximizada não cobre a barra de tarefas
        FormBorderStyle = FormBorderStyle.None;
        WindowState = FormWindowState.Maximized;
    }

    // MARK: Notificações

    /// Chega numa thread de fundo.
    public void CliqueNaNotificacao(string argumento) => BeginInvoke(() =>
    {
        var args = ToastArguments.Parse(argumento);
        if (!args.TryGetValue("id", out var id)) { TrazerParaFrente(); return; }
        var concluir = args.TryGetValue("acao", out var acao) && acao == "concluir";
        var funcao = concluir ? "SinapseCompleteTask" : "SinapseOpenTask";
        Rodar($"window.{funcao} && window.{funcao}({JsonSerializer.Serialize(id)})");
        if (!concluir) TrazerParaFrente();
    });

    public void TrazerParaFrente()
    {
        if (InvokeRequired) { BeginInvoke(TrazerParaFrente); return; }
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Show();
        Activate();
    }

    // MARK: Janela

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x112) // WM_SYSCOMMAND
        {
            var i = ((int)(m.WParam.ToInt64() & 0xFFF0) - 0x100) / 0x10;
            if (m.WParam.ToInt64() is >= 0x100 and < 0xF000 && i < comandos.Length) { comandos[i].Acao(); return; }
        }
        base.WndProc(ref m);
        if (m.Msg == BotaoCriado) Contador.Mostrar(Handle, contador); // o Explorer (re)criou o botão na barra
    }

    void RestaurarPosicao()
    {
        try
        {
            var p = JsonSerializer.Deserialize<Posicao>(File.ReadAllText(Dados.ArquivoJanela))!;
            var area = new Rectangle(p.X, p.Y, p.Largura, p.Altura);
            // Só vale se a barra de título ainda aparece em algum monitor
            if (!Screen.AllScreens.Any(t => t.WorkingArea.IntersectsWith(new Rectangle(area.X + 40, area.Y, Math.Max(1, area.Width - 80), 30)))) return;
            StartPosition = FormStartPosition.Manual;
            Bounds = area;
            if (p.Maximizada) WindowState = FormWindowState.Maximized;
        }
        catch { }
    }

    // Já com a escala do monitor aplicada: numa tela pequena, a janela não passa das bordas
    void CaberNaTela()
    {
        if (WindowState != FormWindowState.Normal) return;
        var tela = Screen.FromControl(this).WorkingArea;
        if (Width <= tela.Width && Height <= tela.Height) return;
        Size = new Size(Math.Min(Width, tela.Width), Math.Min(Height, tela.Height));
        Location = new Point(tela.X + (tela.Width - Width) / 2, tela.Y + (tela.Height - Height) / 2);
    }

    void GuardarPosicao()
    {
        try
        {
            var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            var maximizada = (antesDaTelaCheia?.Estado ?? WindowState) == FormWindowState.Maximized;
            Dados.Gravar(Dados.ArquivoJanela, JsonSerializer.SerializeToUtf8Bytes(new Posicao(b.X, b.Y, b.Width, b.Height, maximizada)));
        }
        catch { }
    }

    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (podeFechar || e.Cancel) return;
        GuardarPosicao();
        if (!paginaPronta || e.CloseReason == CloseReason.WindowsShutDown) return;
        e.Cancel = true; // fecha depois que a página confirmar que salvou
        await Descarregar();
        podeFechar = true;
        Close();
    }
}
