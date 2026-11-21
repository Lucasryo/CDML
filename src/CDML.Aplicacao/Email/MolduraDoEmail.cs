using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CDML.Aplicacao.Email;

/// <summary>O tipo do e-mail escolhe o ícone do topo (chave, cadeado, recibo, ✓).</summary>
public enum TipoDeEmail
{
    Acesso,
    Senha,
    Cobranca,
    Teste,
}

/// <summary>Um campo do cartão: rótulo e valor ("Usuário", "Senha provisória"). <paramref name="Codigo"/>: fonte fixa, para copiar.</summary>
public sealed record LinhaDeDestaque(string Rotulo, string Valor, bool Codigo = false);

/// <summary>O valor grande do cartão (cobrança, recibo) e a linha embaixo ("Vence em 25/11/2026").</summary>
public sealed record ValorEmDestaque(decimal Valor, string Linha);

/// <summary>O botão do e-mail. Só endereço http(s) completo vira link; qualquer outro vai como texto.</summary>
public sealed record BotaoDoEmail(string Texto, string Endereco);

/// <summary>
/// Quem assina o e-mail: vem da Configuração da clínica e do endereço público do sistema. Vazio (nulo ou em branco) = a linha
/// não entra. <paramref name="EnderecoPublico"/>: a raiz do próprio sistema (ex.: https://cdml.clinica.exemplo), de onde vêm o
/// logo e o ícone. Sem ele, o topo mostra o nome da clínica em texto sobre a faixa de cor.
/// </summary>
public sealed record RodapeDoEmail(string? Clinica, string? Telefone, string? Endereco = null, string? EnderecoPublico = null)
{
    public static RodapeDoEmail Vazio { get; } = new(null, null);
}

/// <summary>O que um e-mail diz: tipo, título curto, pré-cabeçalho, frases curtas e, se precisar, campos, valor, botão e notas.</summary>
public sealed record EmailNaMoldura(
    string Titulo,
    IReadOnlyList<string> Paragrafos,
    IReadOnlyList<LinhaDeDestaque>? Destaque = null,
    BotaoDoEmail? Botao = null,
    IReadOnlyList<string>? Notas = null,
    TipoDeEmail Tipo = TipoDeEmail.Teste,
    string? PreCabecalho = null,
    ValorEmDestaque? Valor = null,
    bool AvisoDeSeguranca = false);

/// <summary>As duas versões do mesmo e-mail (multipart): HTML e texto puro.</summary>
public sealed record CorpoDoEmail(string Html, string Texto);

/// <summary>
/// A moldura única de todo e-mail do CDML (dono, 21/11/2026: e-mail só por SMTP da própria VPS, com modelo e moldura; a v1 foi
/// recusada por "amadora, sem vida"; esta é a v2, no nível dos e-mails transacionais de banco e SaaS: marca no topo, faixa de cor,
/// ícone por tipo, título grande, um cartão com cara de produto, um botão forte e um rodapé de empresa).
///
/// Estrutura (de cima para baixo), aprendida dos transacionais de Nubank, Inter, iFood, Mercado Pago, Stripe e Linear:
/// 1. Faixa de cor da marca (lagoa #017CA7) com o LOGO da clínica em PNG (2x, largura e altura fixas, alt com o nome), o ícone
///    do assunto e o título grande em branco: em um segundo a pessoa sabe de quem é e do que se trata.
/// 2. Uma frase de abertura, curta.
/// 3. O cartão: o dado que importa, com cara de produto (valor grande e vencimento; usuário e senha em campos; PIX em caixa
///    própria, pronta para copiar).
/// 4. Um botão de 48, cheio, em lagoa; o endereço escrito embaixo para quem não consegue tocar.
/// 5. Apoio em letra menor (no máximo duas frases) e, nos e-mails de acesso e senha, o aviso de segurança.
/// 6. Rodapé de empresa: logo pequeno, nome, endereço, telefone (linha some se vazia) e "E-mail automático, não responda".
///
/// Imagens: só do próprio domínio do sistema (/email/*.png, servidas pelo CDML com cache longo), sem pixel e sem parâmetro por
/// destinatário: não é rastreio. Com imagem bloqueada, o alt e a faixa de cor seguram a marca; sem endereço público, o nome da
/// clínica entra em texto. HTML de e-mail: tabelas, CSS em linha, 600 de largura, sem script, sem fonte externa (pilha do
/// sistema). Celular: uma coluna, texto de 16, botão de 48 na largura toda. Modo escuro: color-scheme, prefers-color-scheme
/// (Apple Mail, Outlook novo) e [data-ogsc] (Outlook.com); a faixa lagoa e o branco do logo funcionam nos dois.
/// Design system v6: sem azul-marinho (o #162D4A só existe dentro do PNG do logo), sem gradiente, sem faixa lateral, sem emoji.
/// Todo conteúdo que vem de gente é escapado; o HTML do modelo da régua é a única exceção (Embrulhar).
/// </summary>
public static partial class MolduraDoEmail
{
    private const string Fonte = "-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Helvetica,Arial,sans-serif";
    private const string Mono = "ui-monospace,SFMono-Regular,Menlo,Consolas,'Liberation Mono',monospace";
    private const string Texto = "#1D2022";
    private const string Suave = "#65696F";
    private const string Fio = "#E4E6E9";
    private const string FioControle = "#C9CDD2";
    private const string Fundo = "#F2F4F6";
    private const string Superficie2 = "#F7F8F9";
    private const string Acao = "#017CA7";
    private const string AcaoTexto = "#00729B";

    /// <summary>A frase fixa do rodapé: o e-mail é automático.</summary>
    public const string AvisoAutomatico = "E-mail automático, não responda.";

    /// <summary>O aviso dos e-mails de acesso e senha.</summary>
    public const string AvisoDeSeguranca = "Por segurança, a clínica nunca pede sua senha por e-mail ou telefone.";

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

        if (email.Valor is not null || email.Destaque is { Count: > 0 })
        {
            miolo.Append(Cartao(email.Valor, email.Destaque));
        }

        if (email.Botao is { } botao)
        {
            miolo.Append(Botao(botao));
        }

        miolo.Append(Apoio(email.Notas, email.AvisoDeSeguranca));
        var html = Pagina(email.Tipo, email.Titulo, PreCabecalho(email), miolo.ToString(), rodape);
        return new CorpoDoEmail(html, TextoPuro(email, rodape));
    }

    /// <summary>
    /// Embrulha um corpo que já vem pronto (o modelo configurável da régua de cobrança): o HTML do modelo entra como está, o texto
    /// do modelo vira a versão em texto puro. O valor grande (se houver) entra num cartão acima, e o PIX copia e cola que o modelo
    /// traz (BR Code: começa em 000201 e fecha com 6304 + CRC) vira uma caixa própria, pronta para copiar.
    /// </summary>
    public static CorpoDoEmail Embrulhar(string titulo, string htmlDoModelo, string textoDoModelo, RodapeDoEmail rodape,
        TipoDeEmail tipo = TipoDeEmail.Cobranca, ValorEmDestaque? valor = null, string? preCabecalho = null)
    {
        ArgumentNullException.ThrowIfNull(rodape);
        var corpo = new StringBuilder();
        if (valor is not null)
        {
            corpo.Append(Cartao(valor, null));
        }

        var modelo = PixDoModelo().Replace(htmlDoModelo ?? string.Empty, m => CaixaDoPix(m.Groups[1].Value));
        corpo.Append(CultureInfo.InvariantCulture,
            $"<div class=\"cdml-texto cdml-modelo\" style=\"font-size:16px;line-height:24px;color:{Texto}\">{modelo}</div>");
        var primeira = (textoDoModelo ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? titulo;
        var pre = string.IsNullOrWhiteSpace(preCabecalho)
            ? (valor is null ? primeira : $"{Dinheiro(valor.Valor)} · {valor.Linha}")
            : preCabecalho.Trim();
        var html = Pagina(tipo, titulo, pre, corpo.ToString(), rodape);
        var texto = new StringBuilder();
        texto.Append(titulo.Trim()).Append("\n\n");
        if (valor is not null)
        {
            texto.Append("Valor: ").Append(Dinheiro(valor.Valor)).Append('\n').Append(valor.Linha).Append("\n\n");
        }

        texto.Append((textoDoModelo ?? string.Empty).Trim()).Append("\n\n");
        texto.Append(RodapeEmTexto(rodape, aviso: false));
        return new CorpoDoEmail(html, texto.ToString());
    }

    /// <summary>As linhas do rodapé, na ordem, sem linha vazia: clínica, endereço, telefone (se houver) e o aviso fixo.</summary>
    public static IReadOnlyList<string> LinhasDoRodape(RodapeDoEmail rodape)
    {
        ArgumentNullException.ThrowIfNull(rodape);
        var linhas = new List<string>();
        if (!string.IsNullOrWhiteSpace(rodape.Clinica))
        {
            linhas.Add(rodape.Clinica.Trim());
        }

        if (!string.IsNullOrWhiteSpace(rodape.Endereco))
        {
            linhas.Add(rodape.Endereco.Trim());
        }

        if (!string.IsNullOrWhiteSpace(rodape.Telefone))
        {
            linhas.Add($"Para falar com a clínica: {rodape.Telefone.Trim()}");
        }

        linhas.Add(AvisoAutomatico);
        return linhas;
    }

    /// <summary>O endereço, se for http(s) completo; nulo para qualquer outra coisa ("javascript:", relativo, vazio).</summary>
    public static string? EnderecoSeguro(string? endereco) =>
        Uri.TryCreate((endereco ?? string.Empty).Trim(), UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? uri.AbsoluteUri
            : null;

    /// <summary>O endereço de uma imagem do próprio sistema (/email/…), ou nulo sem endereço público válido.</summary>
    public static string? Imagem(RodapeDoEmail rodape, string arquivo)
    {
        ArgumentNullException.ThrowIfNull(rodape);
        return EnderecoSeguro(rodape.EnderecoPublico) is { } raiz ? $"{raiz.TrimEnd('/')}/email/{arquivo}" : null;
    }

    /// <summary>Escapa só os cinco caracteres que abrem HTML (&amp; &lt; &gt; " '). Acento fica como está: o e-mail é UTF-8.</summary>
    private static string H(string s) => (s ?? string.Empty)
        .Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal).Replace("'", "&#39;", StringComparison.Ordinal);

    private static string Dinheiro(decimal v) => v.ToString("C", CultureInfo.GetCultureInfo("pt-BR")).Replace(' ', ' ');

    private static string Paragrafo(string htmlSeguro) =>
        $"<p class=\"cdml-texto\" style=\"margin:0 0 24px;font-size:16px;line-height:24px;color:{Texto}\">{htmlSeguro}</p>";

    private static string PreCabecalho(EmailNaMoldura email)
    {
        if (!string.IsNullOrWhiteSpace(email.PreCabecalho))
        {
            return email.PreCabecalho.Trim();
        }

        if (email.Valor is { } v)
        {
            return $"{Dinheiro(v.Valor)} · {v.Linha}";
        }

        return email.Paragrafos.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p))?.Trim() ?? email.Titulo;
    }

    /// <summary>O cartão: valor grande e a linha do vencimento, e/ou os campos (rótulo em cima, valor numa caixa de campo).</summary>
    private static string Cartao(ValorEmDestaque? valor, IReadOnlyList<LinhaDeDestaque>? campos)
    {
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture,
            $"<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" class=\"cdml-cartao\" " +
            $"style=\"width:100%;margin:0 0 24px;border:1px solid {Fio};border-radius:16px;border-collapse:separate\"><tr><td style=\"padding:24px\">");
        if (valor is not null)
        {
            sb.Append(CultureInfo.InvariantCulture,
                $"<p class=\"cdml-suave\" style=\"margin:0;font-size:14px;line-height:20px;color:{Suave}\">Valor</p>" +
                $"<p class=\"cdml-texto\" style=\"margin:4px 0 0;font-size:32px;line-height:40px;font-weight:700;letter-spacing:-0.5px;color:{Texto}\">{H(Dinheiro(valor.Valor))}</p>" +
                $"<p class=\"cdml-acao\" style=\"margin:8px 0 0;font-size:14px;line-height:20px;font-weight:600;color:{AcaoTexto}\">{H(valor.Linha)}</p>");
        }

        var primeiro = valor is null;
        foreach (var c in campos ?? [])
        {
            var topo = primeiro ? "0" : "16px";
            primeiro = false;
            var fonte = c.Codigo ? $"font-family:{Mono};letter-spacing:0.5px;" : string.Empty;
            sb.Append(CultureInfo.InvariantCulture,
                $"<p class=\"cdml-suave\" style=\"margin:{topo} 0 8px;font-size:14px;line-height:20px;color:{Suave}\">{H(c.Rotulo)}</p>" +
                $"<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"width:100%;border-collapse:separate\"><tr>" +
                $"<td class=\"cdml-campo\" style=\"padding:12px 16px;border:1px solid {FioControle};border-radius:12px;background:#FFFFFF;" +
                $"font-size:16px;line-height:24px;font-weight:600;color:{Texto};word-break:break-all;{fonte}\">{H(c.Valor)}</td></tr></table>");
        }

        sb.Append("</td></tr></table>");
        return sb.ToString();
    }

    /// <summary>A caixa do PIX copia e cola: rótulo, o código em fonte fixa (quebra em qualquer ponto) e a instrução curta.</summary>
    private static string CaixaDoPix(string codigoJaEscapado) =>
        $"</p><table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" class=\"cdml-pix\" " +
        $"style=\"width:100%;margin:8px 0 24px;background:{Superficie2};border-radius:12px;border-collapse:separate\"><tr><td style=\"padding:16px\">" +
        $"<p class=\"cdml-acao\" style=\"margin:0 0 8px;font-size:14px;line-height:20px;font-weight:700;color:{AcaoTexto}\">PIX copia e cola</p>" +
        $"<p class=\"cdml-texto\" style=\"margin:0;font-family:{Mono};font-size:14px;line-height:20px;color:{Texto};word-break:break-all\">{codigoJaEscapado}</p>" +
        $"<p class=\"cdml-suave\" style=\"margin:8px 0 0;font-size:14px;line-height:20px;color:{Suave}\">Copie o código e cole no app do seu banco, na área PIX.</p>" +
        "</td></tr></table><p style=\"margin:0\">";

    // O rótulo que o modelo põe antes do código ("PIX copia e cola:") entra na caixa, que já tem o seu: não aparece duas vezes.
    [GeneratedRegex(@"(?:PIX copia e cola:?\s*(?:<br\s*/?>)?\s*)?(000201[0-9A-Za-z .*\-/:@]{20,}?6304[0-9A-Fa-f]{4})", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex PixDoModelo();

    private static string Botao(BotaoDoEmail botao)
    {
        if (EnderecoSeguro(botao.Endereco) is not { } endereco)
        {
            // Endereço que não é http(s) completo nunca vira link (nada de "javascript:"): vai como texto, e o e-mail sai.
            return Paragrafo($"{H(botao.Texto)}: {H(botao.Endereco ?? string.Empty)}");
        }

        var e = H(endereco);
        // 48 de altura (14 + 20 + 14): a célula pinta o fundo (o Outlook ignora fundo em <a>), o <a> cobre a célula toda. Na
        // largura toda no celular (.cdml-botao-caixa).
        return $"<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" class=\"cdml-botao-caixa\" style=\"margin:0 0 16px;border-collapse:separate\"><tr>" +
               $"<td class=\"cdml-botao\" align=\"center\" bgcolor=\"{Acao}\" style=\"border-radius:12px;background:{Acao}\">" +
               $"<a href=\"{e}\" target=\"_blank\" rel=\"noopener\" style=\"display:block;padding:14px 32px;font-family:{Fonte};font-size:16px;" +
               $"line-height:20px;font-weight:700;color:#FFFFFF;text-decoration:none;border-radius:12px\">{H(botao.Texto)}</a></td></tr></table>" +
               $"<p class=\"cdml-suave\" style=\"margin:0 0 24px;font-size:12px;line-height:16px;color:{Suave};word-break:break-all\">" +
               $"Ou copie no navegador: <a href=\"{e}\" style=\"color:{AcaoTexto}\">{e}</a></p>";
    }

    private static string Apoio(IReadOnlyList<string>? notas, bool seguranca)
    {
        var sb = new StringBuilder();
        foreach (var n in (notas ?? []).Where(n => !string.IsNullOrWhiteSpace(n)))
        {
            sb.Append(CultureInfo.InvariantCulture, $"<p class=\"cdml-suave\" style=\"margin:0 0 8px;font-size:14px;line-height:20px;color:{Suave}\">{H(n.Trim())}</p>");
        }

        if (seguranca)
        {
            sb.Append(CultureInfo.InvariantCulture,
                $"<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" class=\"cdml-seguranca\" " +
                $"style=\"width:100%;margin:16px 0 0;background:{Superficie2};border-radius:12px;border-collapse:separate\"><tr>" +
                $"<td class=\"cdml-suave\" style=\"padding:12px 16px;font-size:14px;line-height:20px;color:{Suave}\">{H(AvisoDeSeguranca)}</td></tr></table>");
        }

        return sb.ToString();
    }

    private static string Icone(TipoDeEmail tipo) => tipo switch
    {
        TipoDeEmail.Acesso => "icone-acesso.png",
        TipoDeEmail.Senha => "icone-senha.png",
        TipoDeEmail.Cobranca => "icone-cobranca.png",
        _ => "icone-teste.png",
    };

    private static string Pagina(TipoDeEmail tipo, string titulo, string preCabecalho, string miolo, RodapeDoEmail rodape)
    {
        var nome = string.IsNullOrWhiteSpace(rodape.Clinica) ? "Clínica" : rodape.Clinica.Trim();
        var logo = Imagem(rodape, "logo-branca.png");
        var icone = Imagem(rodape, Icone(tipo));
        var marca = logo is not null
            ? $"<img src=\"{H(logo)}\" width=\"170\" height=\"32\" alt=\"{H(nome)}\" style=\"display:block;width:170px;height:32px;border:0;outline:none;color:#FFFFFF;font-family:{Fonte};font-size:16px;font-weight:700\">"
            : $"<p style=\"margin:0;font-family:{Fonte};font-size:16px;line-height:24px;font-weight:700;color:#FFFFFF\">{H(nome)}</p>";
        var iconeHtml = icone is not null
            ? $"<img src=\"{H(icone)}\" width=\"64\" height=\"64\" alt=\"\" style=\"display:block;width:64px;height:64px;border:0;margin:0 0 16px\">"
            : string.Empty;
        var rodapeLogo = string.Empty;
        if (Imagem(rodape, "logo-grafite.png") is { } lg)
        {
            rodapeLogo = $"<img src=\"{H(lg)}\" width=\"128\" height=\"24\" alt=\"{H(nome)}\" class=\"cdml-logo-claro\" style=\"display:block;width:128px;height:24px;border:0;margin:0 auto 12px;color:{Suave};font-size:14px\">";
            if (Imagem(rodape, "logo-rodape-branca.png") is { } lb)
            {
                rodapeLogo += $"<!--[if !mso]><!--><img src=\"{H(lb)}\" width=\"128\" height=\"24\" alt=\"\" class=\"cdml-logo-escuro\" style=\"display:none;width:128px;height:0;border:0;margin:0 auto;max-height:0;overflow:hidden\"><!--<![endif]-->";
            }
        }

        var rodapeHtml = string.Join("<br>", LinhasDoRodape(rodape).Select(H));
        return "<!doctype html><html lang=\"pt-BR\" xmlns=\"http://www.w3.org/1999/xhtml\"><head><meta charset=\"utf-8\">" +
               "<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><meta name=\"x-apple-disable-message-reformatting\">" +
               "<meta name=\"color-scheme\" content=\"light dark\"><meta name=\"supported-color-schemes\" content=\"light dark\">" +
               $"<title>{H(titulo)}</title><style>" +
               "body{margin:0;padding:0}img{-ms-interpolation-mode:bicubic}" +
               "@media (max-width:620px){.cdml-caixa{width:100%!important;border-radius:0!important;border-width:0!important}.cdml-fora{padding:0!important}" +
               ".cdml-faixa{padding:24px 16px 32px!important;border-radius:0!important}.cdml-miolo{padding:24px 16px 32px!important}.cdml-rodape{padding:24px 16px!important}" +
               ".cdml-titulo{font-size:24px!important;line-height:32px!important}.cdml-botao-caixa{width:100%!important}}" +
               "@media (prefers-color-scheme:dark){.cdml-fundo{background:#121416!important}.cdml-caixa{background:#1A1C1F!important;border-color:#33373C!important}" +
               ".cdml-texto{color:#E6E8EA!important}.cdml-suave{color:#A6ABB1!important}.cdml-acao{color:#3DB8E3!important}" +
               ".cdml-cartao{border-color:#33373C!important}.cdml-campo{background:#26292D!important;border-color:#4A4F55!important;color:#E6E8EA!important}" +
               ".cdml-pix,.cdml-seguranca{background:#26292D!important}.cdml-rodape{border-color:#33373C!important}" +
               ".cdml-logo-claro{display:none!important}.cdml-logo-escuro{display:block!important;height:24px!important;max-height:none!important;margin:0 auto 12px!important}" +
               ".cdml-modelo [style*=background]:not(.cdml-pix){background:#26292D!important}.cdml-modelo [style*=color]:not(.cdml-acao):not(.cdml-suave),.cdml-modelo [style*=background]{color:#E6E8EA!important}.cdml-modelo .cdml-suave{color:#A6ABB1!important}" +
               ".cdml-suave a{color:#3DB8E3!important}}" +
               "[data-ogsc] .cdml-texto{color:#E6E8EA!important}[data-ogsc] .cdml-suave{color:#A6ABB1!important}[data-ogsc] .cdml-acao{color:#3DB8E3!important}" +
               "[data-ogsc] .cdml-campo{background:#26292D!important;color:#E6E8EA!important}" +
               "</style></head>" +
               $"<body class=\"cdml-fundo\" style=\"margin:0;padding:0;background:{Fundo};-webkit-text-size-adjust:100%\">" +
               $"<div style=\"display:none;max-height:0;overflow:hidden;opacity:0;mso-hide:all\">{H(preCabecalho)}&#8204;&nbsp;&#8204;&nbsp;&#8204;&nbsp;&#8204;&nbsp;</div>" +
               $"<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" class=\"cdml-fundo\" bgcolor=\"{Fundo}\" style=\"background:{Fundo}\">" +
               "<tr><td align=\"center\" class=\"cdml-fora\" style=\"padding:32px 16px\">" +
               $"<table role=\"presentation\" width=\"600\" cellpadding=\"0\" cellspacing=\"0\" class=\"cdml-caixa\" bgcolor=\"#FFFFFF\" " +
               $"style=\"width:600px;max-width:100%;background:#FFFFFF;border:1px solid {Fio};border-radius:16px;border-collapse:separate\">" +
               $"<tr><td class=\"cdml-faixa\" bgcolor=\"{Acao}\" style=\"padding:32px 40px 40px;background:{Acao};border-radius:16px 16px 0 0;font-family:{Fonte}\">" +
               $"<div style=\"margin:0 0 32px\">{marca}</div>" +
               iconeHtml +
               $"<h1 class=\"cdml-titulo\" style=\"margin:0;font-family:{Fonte};font-size:28px;line-height:36px;font-weight:700;letter-spacing:-0.5px;color:#FFFFFF\">{H(titulo)}</h1>" +
               "</td></tr>" +
               $"<tr><td class=\"cdml-miolo\" style=\"padding:32px 40px 40px;font-family:{Fonte}\">" +
               miolo +
               "</td></tr>" +
               $"<tr><td class=\"cdml-rodape\" align=\"center\" style=\"padding:24px 40px 32px;border-top:1px solid {Fio};font-family:{Fonte};text-align:center\">" +
               rodapeLogo +
               $"<p class=\"cdml-suave\" style=\"margin:0;font-size:12px;line-height:20px;color:{Suave}\">{rodapeHtml}</p>" +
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

        if (email.Valor is { } v)
        {
            sb.Append("Valor: ").Append(Dinheiro(v.Valor)).Append('\n').Append(v.Linha).Append("\n\n");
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

        sb.Append(RodapeEmTexto(rodape, email.AvisoDeSeguranca));
        return sb.ToString();
    }

    private static string RodapeEmTexto(RodapeDoEmail rodape, bool aviso) =>
        (aviso ? AvisoDeSeguranca + "\n\n" : string.Empty) + "--\n" + string.Join('\n', LinhasDoRodape(rodape)) + "\n";
}
