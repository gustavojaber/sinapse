using System.Text;
using System.Text.Json;

namespace Sinapse;

/// Arquivos do Sinapse: tasks, backups diários e a página do app.
static class Dados
{
    static readonly UTF8Encoding Utf8 = new(false);

    public static readonly string Pasta = Criar(Environment.SpecialFolder.ApplicationData, "Sinapse");
    public static readonly string Backups = Directory.CreateDirectory(Path.Combine(Pasta, "Backups")).FullName;
    public static readonly string PastaLocal = Criar(Environment.SpecialFolder.LocalApplicationData, "Sinapse");
    public static readonly string Arquivo = Path.Combine(Pasta, "dados.json");
    public static readonly string ArquivoJanela = Path.Combine(PastaLocal, "janela.json");

    // Página atualizada pelo usuário e página original (vem dentro do .exe)
    static readonly string PastaPersonalizada = Directory.CreateDirectory(Path.Combine(Pasta, "pagina")).FullName;
    static readonly string PastaOriginal = Directory.CreateDirectory(Path.Combine(PastaLocal, "pagina")).FullName;
    static string HtmlPersonalizado => Path.Combine(PastaPersonalizada, "sinapse.html");

    static string Criar(Environment.SpecialFolder base_, string nome) =>
        Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(base_), nome)).FullName;

    /// Conteúdo salvo, ou "null" quando não existe ou não é um JSON válido.
    public static string Ler()
    {
        try
        {
            var json = File.ReadAllText(Arquivo, Utf8);
            using var _ = JsonDocument.Parse(json);
            return json;
        }
        catch { return "null"; }
    }

    /// Salva e mantém uma cópia por dia (últimos 60 dias).
    public static void Salvar(string json)
    {
        Gravar(Arquivo, Utf8.GetBytes(json));
        Gravar(Path.Combine(Backups, $"sinapse-{DateTime.Now:yyyy'-'MM'-'dd}.json"), Utf8.GetBytes(json));
        foreach (var velho in Directory.GetFiles(Backups, "sinapse-*.json").OrderDescending(StringComparer.Ordinal).Skip(60))
            File.Delete(velho);
    }

    /// Grava num temporário e troca de uma vez, para nunca deixar um arquivo pela metade.
    public static void Gravar(string destino, byte[] conteudo)
    {
        var tmp = destino + ".tmp";
        File.WriteAllBytes(tmp, conteudo);
        File.Move(tmp, destino, true);
    }

    /// Pasta com o sinapse.html que deve ser aberto.
    public static string PastaDaPagina()
    {
        if (File.Exists(HtmlPersonalizado)) return PastaPersonalizada;
        using var origem = typeof(Dados).Assembly.GetManifestResourceStream("sinapse.html")!;
        using var memoria = new MemoryStream();
        origem.CopyTo(memoria);
        Gravar(Path.Combine(PastaOriginal, "sinapse.html"), memoria.ToArray());
        return PastaOriginal;
    }

    public static void TrocarPagina(string arquivo) => Gravar(HtmlPersonalizado, File.ReadAllBytes(arquivo));
    public static void VoltarAPaginaOriginal() => File.Delete(HtmlPersonalizado);

    public static void Registrar(string linha)
    {
        try { File.AppendAllText(Path.Combine(Pasta, "notificacoes.log"), $"{DateTime.Now:s} {linha}{Environment.NewLine}", Utf8); }
        catch { }
    }
}
