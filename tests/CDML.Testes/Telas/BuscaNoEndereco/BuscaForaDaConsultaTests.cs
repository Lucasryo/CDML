using System.Text.RegularExpressions;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// v114 (LGPD, uso real): texto livre (a busca, um nome, um motivo com o nome do paciente) nunca vai na CONSULTA do endereço
/// (<c>?busca=</c>): a consulta chega ao servidor e fica no registro de acesso do Nginx. Vai no fragmento (<c>#busca=</c>), que o
/// navegador não manda (<see cref="BuscaNoEndereco"/>). Conferidor: reprova parâmetro de texto novo na consulta e a montagem de
/// <c>?busca=</c>/<c>&amp;motivo=</c> no código. Parâmetro novo de vocabulário fechado (aba, situação, código) entra na lista,
/// com o motivo. Prova negativa (feita): com o <c>&amp;motivo=</c> da troca de volta ou um <c>SupplyParameterFromQuery(Name =
/// "busca")</c>, o conferidor cai.
/// </summary>
public class BuscaForaDaConsultaTests
{
    /// <summary>Os parâmetros de texto da consulta que NÃO são texto livre: vocabulário fechado, código, número ou sinal.</summary>
    private static readonly HashSet<string> Fechados = new(StringComparer.Ordinal)
    {
        "aba", "abrir", "acao", "ate", "avisado", "de", "definir", "dia", "doc", "enviada", "expirou", "grupo", "hora", "ids", "lote",
        "mes", "modo", "origem", "passo", "pendencia", "prazo", "profissional", "saiu", "salva", "situacao", "tipo", "venceu", "visao",
        "vista",
        "codigo",       // o código de conferência impresso no documento (não é dado de pessoa)
        "conversa",     // o id da conversa do CRM
        "procedimento", // o código TUSS
        "senha",        // só o sinal "1" de senha salva no portal
        "sala",         // v115: só o sinal "falhou" da sala da teleconsulta que não abriu (portal)
        "teleconsulta", // v115: só o sinal "aceita" depois do aceite da teleconsulta (portal)
        "valor",        // número
        "voltar",       // o caminho da tela (o pathname + a consulta, que já não leva texto livre)
        "novodia",      // v115: a data (aaaa-mm-dd) que o comando da agenda propõe para remarcar
        "novahora",     // v115: a hora (hh:mm) que o comando da agenda propõe para remarcar
        "volta",        // v115: o link do orçamento no portal (prefixo fixo + token de 43 letras, conferido em VoltaSegura)
    };

    /// <summary>Montar texto livre na consulta: busca, nome, motivo, texto, CPF, telefone, e-mail.</summary>
    private static readonly Regex TextoNaConsulta = new(@"[?&](busca|nome|motivo|texto|q|cpf|telefone|email)=|\[""busca""\]\s*=(?>\s*)(?!null|"")",
        RegexOptions.Compiled);

    private static readonly Regex ParametroDeTexto = new(@"\[SupplyParameterFromQuery\(Name\s*=\s*""([^""]+)""\)\]\s*public\s+string",
        RegexOptions.Compiled);

    private static string Raiz => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static IEnumerable<(string Arquivo, string Texto)> Fontes()
    {
        var web = Path.Combine(Raiz, "src", "CDML.Web");
        foreach (var arquivo in Directory.EnumerateFiles(web, "*.*", SearchOption.AllDirectories)
                     .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal)
                                 || (f.EndsWith(".js", StringComparison.Ordinal) && f.Contains($"{Path.DirectorySeparatorChar}js{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                                 && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                                 // A prévia (só com Telas__Previa, dados fictícios) recebe o nome do profissional fictício da assinatura.
                                 && !f.Contains($"{Path.DirectorySeparatorChar}Previa{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            yield return (Path.GetRelativePath(Raiz, arquivo), File.ReadAllText(arquivo));
        }
    }

    /// <summary>Tira comentários (// …, /// …, @* … *@ e /* … */): o conferidor olha o código.</summary>
    private static string SemComentarios(string texto) =>
        Regex.Replace(Regex.Replace(Regex.Replace(texto, @"@\*.*?\*@", " ", RegexOptions.Singleline), @"/\*.*?\*/", " ", RegexOptions.Singleline),
            @"(?<![:""'])//.*$", " ", RegexOptions.Multiline);

    [Fact]
    public void Nenhuma_tela_le_texto_livre_da_consulta()
    {
        var novos = Fontes().SelectMany(f => ParametroDeTexto.Matches(SemComentarios(f.Texto)).Select(m => (f.Arquivo, Nome: m.Groups[1].Value)))
            .Where(p => !Fechados.Contains(p.Nome)).Select(p => $"{p.Arquivo}: ?{p.Nome}=").ToList();
        novos.Should().BeEmpty("texto livre vai no fragmento (BuscaNoEndereco); vocabulário fechado entra na lista Fechados, com o motivo");
    }

    [Fact]
    public void Nenhum_codigo_monta_texto_livre_na_consulta()
    {
        var achados = Fontes().SelectMany(f => SemComentarios(f.Texto).Split('\n').Select((l, i) => (f.Arquivo, Linha: i + 1, Texto: l)))
            .Where(l => TextoNaConsulta.IsMatch(l.Texto)).Select(l => $"{l.Arquivo}:{l.Linha}: {l.Texto.Trim()}").ToList();
        achados.Should().BeEmpty("a consulta chega ao servidor e fica no registro de acesso; use BuscaNoEndereco.Com/NoFragmento");
    }

    [Fact]
    public void A_busca_vai_e_volta_pelo_fragmento_e_a_consulta_antiga_sai()
    {
        BuscaNoEndereco.Com("receber?origem=Convenio", "Maria Fictícia da Silva").Should().Be("receber?origem=Convenio#busca=Maria%20Fict%C3%ADcia%20da%20Silva");
        BuscaNoEndereco.Ler("https://clinica.exemplo/receber?origem=Convenio#busca=Maria%20Fict%C3%ADcia%20da%20Silva").Should().Be("Maria Fictícia da Silva");
        BuscaNoEndereco.Com("receber#busca=antiga", null).Should().Be("receber");
        BuscaNoEndereco.Ler("receber?busca=Consulta%20Antiga").Should().BeNull("a consulta antiga não é lida");
        BuscaNoEndereco.NoFragmento("recepcao/caixa?acao=saida&valor=10.00", "motivo", "Devolução a Joana Fictícia: ajuste de valor")
            .Should().StartWith("recepcao/caixa?acao=saida&valor=10.00#motivo=").And.NotContain("&motivo=");
        BuscaNoEndereco.DoFragmento("recepcao/caixa?acao=saida#motivo=Devolu%C3%A7%C3%A3o%20a%20Joana", "motivo").Should().Be("Devolução a Joana");

        Enderecos.Receber(SituacaoDoTitulo.EmAberto, OrigemDoTitulo.Convenio, "Convênio Fictício A").Should().NotContain("?busca").And.NotContain("&busca").And.EndWith("#busca=Conv%C3%AAnio%20Fict%C3%ADcio%20A");
    }
}
