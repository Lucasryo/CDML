using System.Globalization;
using System.Text;

namespace CDML.Aplicacao.Email;

/// <summary>Uma linha do bloco de destaque: o rótulo e o valor ("Usuário", "Senha provisória", "PIX copia e cola").</summary>
/// <param name="Codigo">Texto para copiar (senha, PIX): fonte de largura fixa e quebra em qualquer ponto.</param>
public sealed record LinhaDeDestaque(string Rotulo, string Valor, bool Codigo = false);

/// <summary>O botão do e-mail. Só endereço http(s) completo vira link; qualquer outro vai como texto.</summary>
public sealed record BotaoDoEmail(string Texto, string Endereco);

/// <summary>O rodapé: vem da Configuração da clínica. Vazio (nulo ou em branco) = a linha não entra.</summary>
public sealed record RodapeDoEmail(string? Clinica, string? Telefone)
{
    public static RodapeDoEmail Vazio { get; } = new(null, null);
}

/// <summary>O que um e-mail diz: título, parágrafos curtos, um destaque opcional, um botão opcional e notas em letra menor.</summary>
public sealed record EmailNaMoldura(
    string Titulo,
    IReadOnlyList<string> Paragrafos,
    IReadOnlyList<LinhaDeDestaque>? Destaque = null,
    BotaoDoEmail? Botao = null,
    IReadOnlyList<string>? Notas = null);

/// <summary>As duas versões do mesmo e-mail (multipart): HTML e texto puro.</summary>
public sealed record CorpoDoEmail(string Html, string Texto);

/// <summary>
/// A moldura única de todo e-mail do CDML (pedido do dono, 21/11/2026: e-mail só por SMTP, com modelo e moldura). Um lugar só:
/// acesso do portal, redefinição de senha, régua de cobrança e e-mail de teste passam por aqui.
///
/// Por que assim (HTML de e-mail não é HTML de tela):
/// - Tabelas e CSS inline, largura 600, sem script, sem fonte externa (pilha de fontes do sistema): Gmail e Outlook descartam o resto.
/// - O logo é TEXTO (o nome da clínica com o ponto lagoa), não imagem. Gmail e Outlook tiram SVG embutido e bloqueiam imagem em
///   data:; imagem remota vem desligada por padrão e parece rastreio; CID pede Content-ID no anexo, que a porta de e-mail não tem.
///   Texto aparece em todo cliente, no modo escuro e no leitor de tela, e não depende de nada de fora.
/// - Celular: uma coluna, texto de 16, botão de 48 de altura (célula com cor de fundo, o "botão à prova de Outlook") e o endereço
///   escrito embaixo, para quem não consegue tocar.
/// - Modo escuro: color-scheme claro/escuro, @media (prefers-color-scheme: dark) (Apple Mail, Outlook.com, Outlook novo) e
///   [data-ogsc] (Outlook.com). O Gmail no celular inverte sozinho as cores claras, e a paleta clara do CDML aguenta a inversão.
/// - Design system v6: branco, fio de 1, lagoa como única cor de ação, sem azul-marinho (o #162D4A é só do logo da clínica, que
///   aqui não entra como imagem), sem gradiente, sem faixa lateral, pouco texto.
/// - Todo conteúdo que vem de gente (nome, valor, texto) é escapado. O HTML do modelo da régua é a única exceção: vem pronto e
///   revisado do cadastro da clínica (Embrulhar).
/// </summary>
public static class MolduraDoEmail
{
    private const string Fonte = "-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Helvetica,Arial,sans-serif";
    private const string Mono = "ui-monospace,SFMono-Regular,Menlo,Consolas,'Liberation Mono',monospace";
    private const string Texto = "#1D2022";
    private const string Suave = "#65696F";
    private const string Fio = "#E4E6E9";
    private const string Fundo = "#F7F8F9";
    private const string Acao = "#017CA7";
    private const string AcaoTexto = "#00729B";
    private const string AcaoSuave = "#EAF6FB";

    /// <summary>A frase fixa do rodapé: o e-mail é automático.</summary>
    public const string AvisoAutomatico = "E-mail automático, não responda.";

    /// <summary>Monta HTML e texto puro de um e-mail descrito em partes. Todo texto é escapado.</summary>
    public static CorpoDoEmail Montar(EmailNaMoldura email, RodapeDoEmail rodape)
    {
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(rodape);
        var miolo = new StringBuilder();
        foreach (var p in email.Paragrafos.Where(p => !string.IsNullOrWhiteSpace(p)))
        {
            miolo.Append(Paragrafo(H(p.Trim())));
        }

        if (email.Destaque is { Count: > 0 } destaque)
        {
            miolo.Append(Destaque(destaque));
        }

        if (email.Botao is { } botao)
        {
            miolo.Append(Botao(botao));
        }

        foreach (var n in (email.Notas ?? []).Where(n => !string.IsNullOrWhiteSpace(n)))
        {
            miolo.Append(CultureInfo.InvariantCulture, $"<p class=\"cdml-suave\" style=\"margin:0 0 16px;font-size:16px;line-height:24px;color:{Suave}\">{H(n.Trim())}</p>");
        }

        var preCabecalho = email.Paragrafos.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p)) ?? email.Titulo;
        var html = Pagina(email.Titulo, preCabecalho, miolo.ToString(), rodape);
        return new CorpoDoEmail(html, TextoPuro(email, rodape));
    }

    /// <summary>
    /// Embrulha um corpo que já vem pronto (o modelo configurável da régua de cobrança): o HTML do modelo entra como está, o texto
    /// do modelo vira a versão em texto puro, e os dois ganham o título e o rodapé da moldura.
    /// </summary>
    public static CorpoDoEmail Embrulhar(string titulo, string htmlDoModelo, string textoDoModelo, RodapeDoEmail rodape)
    {
        ArgumentNullException.ThrowIfNull(rodape);
        var corpo = $"<div class=\"cdml-texto cdml-modelo\" style=\"font-size:16px;line-height:24px;color:{Texto}\">{htmlDoModelo}</div>";
        var primeira = (textoDoModelo ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? titulo;
        var html = Pagina(titulo, primeira, corpo, rodape);
        var texto = new StringBuilder();
        texto.Append(titulo.Trim()).Append("\n\n").Append((textoDoModelo ?? string.Empty).Trim()).Append("\n\n");
        texto.Append(RodapeEmTexto(rodape));
        return new CorpoDoEmail(html, texto.ToString());
    }

    /// <summary>As linhas do rodapé, na ordem, sem linha vazia: clínica (se houver), o aviso fixo, o telefone (se houver).</summary>
    public static IReadOnlyList<string> LinhasDoRodape(RodapeDoEmail rodape)
    {
        ArgumentNullException.ThrowIfNull(rodape);
        var linhas = new List<string>();
        if (!string.IsNullOrWhiteSpace(rodape.Clinica))
        {
            linhas.Add(rodape.Clinica.Trim());
        }

        linhas.Add(AvisoAutomatico);
        if (!string.IsNullOrWhiteSpace(rodape.Telefone))
        {
            linhas.Add($"Para falar com a clínica: {rodape.Telefone.Trim()}");
        }

        return linhas;
    }

    /// <summary>Escapa só os cinco caracteres que abrem HTML (&amp; &lt; &gt; " '). Acento fica como está: o e-mail é UTF-8.</summary>
    private static string H(string s) => (s ?? string.Empty)
        .Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal).Replace("'", "&#39;", StringComparison.Ordinal);

    private static string Paragrafo(string htmlSeguro) =>
        $"<p class=\"cdml-texto\" style=\"margin:0 0 16px;font-size:16px;line-height:24px;color:{Texto}\">{htmlSeguro}</p>";

    private static string Destaque(IReadOnlyList<LinhaDeDestaque> linhas)
    {
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" class=\"cdml-destaque\" bgcolor=\"{AcaoSuave}\" " +
                  $"style=\"width:100%;margin:8px 0 24px;background:{AcaoSuave};border-radius:16px\"><tr><td style=\"padding:16px\">");
        var primeira = true;
        foreach (var l in linhas)
        {
            var topo = primeira ? "0" : "12px";
            primeira = false;
            var fonteDoValor = l.Codigo ? $"font-family:{Mono};word-break:break-all;" : string.Empty;
            sb.Append(CultureInfo.InvariantCulture, $"<p class=\"cdml-suave\" style=\"margin:{topo} 0 0;font-size:14px;line-height:20px;color:{Suave}\">{H(l.Rotulo)}</p>");
            sb.Append(CultureInfo.InvariantCulture, $"<p class=\"cdml-texto\" style=\"margin:0;font-size:16px;line-height:24px;font-weight:600;color:{Texto};{fonteDoValor}\">{H(l.Valor)}</p>");
        }

        sb.Append("</td></tr></table>");
        return sb.ToString();
    }

    private static string Botao(BotaoDoEmail botao)
    {
        if (EnderecoSeguro(botao.Endereco) is not { } endereco)
        {
            // Endereço que não é http(s) completo nunca vira link (nada de "javascript:"): vai como texto, e o e-mail sai.
            return Paragrafo($"{H(botao.Texto)}: {H(botao.Endereco ?? string.Empty)}");
        }

        var e = H(endereco);
        // 48 de altura: 12 + 24 + 12. A célula pinta o fundo (o Outlook ignora fundo em <a>); o <a> cobre a célula toda.
        return $"<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" style=\"margin:8px 0 16px\"><tr>" +
               $"<td class=\"cdml-botao\" bgcolor=\"{Acao}\" style=\"border-radius:999px;background:{Acao}\">" +
               $"<a href=\"{e}\" target=\"_blank\" rel=\"noopener\" style=\"display:inline-block;padding:12px 24px;font-family:{Fonte};font-size:16px;" +
               $"line-height:24px;font-weight:600;color:#FFFFFF;text-decoration:none;border-radius:999px\">{H(botao.Texto)}</a></td></tr></table>" +
               $"<p class=\"cdml-suave\" style=\"margin:0 0 24px;font-size:14px;line-height:20px;color:{Suave};word-break:break-all\">" +
               $"Se o botão não abrir, copie no navegador: <a href=\"{e}\" style=\"color:{AcaoTexto}\">{e}</a></p>";
    }

    /// <summary>O endereço, se for http(s) completo; nulo para qualquer outra coisa ("javascript:", relativo, vazio).</summary>
    public static string? EnderecoSeguro(string? endereco) =>
        Uri.TryCreate((endereco ?? string.Empty).Trim(), UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? uri.AbsoluteUri
            : null;

    private static string Pagina(string titulo, string preCabecalho, string miolo, RodapeDoEmail rodape)
    {
        var marca = string.IsNullOrWhiteSpace(rodape.Clinica)
            ? string.Empty
            : $"<p class=\"cdml-marca\" style=\"margin:0 0 24px;font-size:14px;line-height:20px;font-weight:700;color:{AcaoTexto}\">" +
              $"<span style=\"color:{Acao}\">&#9679;</span>&nbsp;{H(rodape.Clinica.Trim())}</p>";
        var rodapeHtml = string.Join("<br>", LinhasDoRodape(rodape).Select(H));
        var pre = H(preCabecalho.Trim());
        return "<!doctype html><html lang=\"pt-BR\"><head><meta charset=\"utf-8\">" +
               "<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">" +
               "<meta name=\"color-scheme\" content=\"light dark\"><meta name=\"supported-color-schemes\" content=\"light dark\">" +
               $"<title>{H(titulo)}</title><style>" +
               "@media (max-width:620px){.cdml-caixa{width:100%!important}.cdml-miolo{padding:24px 16px!important}.cdml-rodape{padding:16px 16px 24px!important}}" +
               "@media (prefers-color-scheme:dark){.cdml-fundo{background:#121416!important}.cdml-caixa{background:#1A1C1F!important;border-color:#33373C!important}" +
               ".cdml-texto{color:#E6E8EA!important}.cdml-suave{color:#A6ABB1!important}.cdml-marca{color:#3DB8E3!important}" +
               ".cdml-destaque{background:#26292D!important}.cdml-botao{background:#0AA0D2!important}.cdml-botao a{color:#121416!important}" +
               ".cdml-rodape{border-color:#33373C!important}.cdml-suave a{color:#3DB8E3!important}" +
               // O modelo da régua pode trazer fundo e cor em linha: no escuro, tudo dele vai para a paleta escura (nada some).
               ".cdml-modelo [style*=background]{background:#26292D!important}.cdml-modelo [style*=color],.cdml-modelo [style*=background]{color:#E6E8EA!important}}" +
               "[data-ogsc] .cdml-texto{color:#E6E8EA!important}[data-ogsc] .cdml-suave{color:#A6ABB1!important}[data-ogsc] .cdml-marca{color:#3DB8E3!important}" +
               "</style></head>" +
               $"<body class=\"cdml-fundo\" style=\"margin:0;padding:0;background:{Fundo};-webkit-text-size-adjust:100%\">" +
               $"<div style=\"display:none;max-height:0;overflow:hidden;opacity:0\">{pre}</div>" +
               $"<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" class=\"cdml-fundo\" bgcolor=\"{Fundo}\" style=\"background:{Fundo}\">" +
               "<tr><td align=\"center\" style=\"padding:24px 8px\">" +
               $"<table role=\"presentation\" width=\"600\" cellpadding=\"0\" cellspacing=\"0\" class=\"cdml-caixa\" bgcolor=\"#FFFFFF\" " +
               $"style=\"width:600px;max-width:100%;background:#FFFFFF;border:1px solid {Fio};border-radius:16px\">" +
               $"<tr><td class=\"cdml-miolo\" style=\"padding:32px;font-family:{Fonte}\">" +
               marca +
               $"<h1 class=\"cdml-texto\" style=\"margin:0 0 16px;font-family:{Fonte};font-size:24px;line-height:32px;font-weight:700;color:{Texto}\">{H(titulo)}</h1>" +
               miolo +
               "</td></tr>" +
               $"<tr><td class=\"cdml-rodape cdml-suave\" style=\"padding:16px 32px 24px;border-top:1px solid {Fio};font-family:{Fonte};font-size:14px;line-height:20px;color:{Suave}\">" +
               rodapeHtml +
               "</td></tr></table></td></tr></table></body></html>";
    }

    private static string TextoPuro(EmailNaMoldura email, RodapeDoEmail rodape)
    {
        var sb = new StringBuilder();
        sb.Append(email.Titulo.Trim()).Append("\n\n");
        foreach (var p in email.Paragrafos.Where(p => !string.IsNullOrWhiteSpace(p)))
        {
            sb.Append(p.Trim()).Append("\n\n");
        }

        if (email.Destaque is { Count: > 0 } destaque)
        {
            foreach (var l in destaque)
            {
                sb.Append(l.Rotulo).Append(": ").Append(l.Valor).Append('\n');
            }

            sb.Append('\n');
        }

        if (email.Botao is { } botao)
        {
            sb.Append(botao.Texto).Append(": ").Append(EnderecoSeguro(botao.Endereco) ?? botao.Endereco ?? string.Empty).Append("\n\n");
        }

        foreach (var n in (email.Notas ?? []).Where(n => !string.IsNullOrWhiteSpace(n)))
        {
            sb.Append(n.Trim()).Append("\n\n");
        }

        sb.Append(RodapeEmTexto(rodape));
        return sb.ToString();
    }

    private static string RodapeEmTexto(RodapeDoEmail rodape) => "--\n" + string.Join('\n', LinhasDoRodape(rodape)) + "\n";
}
