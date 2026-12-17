using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>Uma linha da ficha impressa: o rótulo, o valor (ou "—") e o marcador estável para o teste e o robô.</summary>
public sealed record LinhaDaFichaImpressa(string Rotulo, string Valor, string Marcador);

/// <summary>
/// A ficha cadastral para imprimir e levar a outra clínica (dono, 17/12/2026, issue #10): identificação, endereço, contato e
/// convênio. Nada clínico (alergia, evolução, diagnóstico): a folha sai da clínica (LGPD).
/// </summary>
public sealed record FichaImpressa(Guid PacienteId, string Nome, IReadOnlyList<LinhaDaFichaImpressa> Linhas, DateTimeOffset EmitidaEm);

/// <summary>Monta a ficha impressa a partir da ficha do paciente. O que não está no cadastro sai "—", nunca palpite.</summary>
public static partial class RegrasDaFichaImpressa
{
    public const string Vazio = "—";

    public static FichaImpressa Montar(FichaDoPaciente ficha, DateTimeOffset emitidaEm)
    {
        ArgumentNullException.ThrowIfNull(ficha);
        var d = ficha.Dados;
        var linhas = new List<LinhaDaFichaImpressa>
        {
            new("Nome completo", Ou(d.Nome), "nome"),
        };
        if (!string.IsNullOrWhiteSpace(d.NomeSocial)) linhas.Add(new("Nome social", d.NomeSocial.Trim(), "nome-social"));
        linhas.Add(new("CPF", Ou(ficha.CpfFormatado), "cpf"));
        linhas.Add(new("Nascimento", Nascimento(d.DataDeNascimento, ficha.Idade), "nascimento"));
        linhas.Add(new("Sexo", Sexo(d.Sexo), "sexo"));
        linhas.Add(new("RG", Ou(Rg(d.ObservacaoAdministrativa)), "rg"));
        linhas.Add(new("Nome da mãe", Ou(Mae(d.ResponsavelNome, d.ResponsavelParentesco)), "mae"));
        linhas.Add(new("Endereço", Ou(d.Endereco), "endereco"));
        linhas.Add(new("Telefones", Ou(Juntar(d.Telefone, d.TelefoneSecundario)), "telefones"));
        linhas.Add(new("E-mail", Ou(d.Email), "email"));

        var carteirinha = ficha.Carteirinhas.Where(c => c.Ativa).OrderBy(c => c.Vencida).FirstOrDefault();
        linhas.Add(new("Convênio", carteirinha?.Convenio ?? "Particular", "convenio"));
        linhas.Add(new("Carteirinha", carteirinha is null ? Vazio : Carteirinha(carteirinha), "carteirinha"));

        if (ficha.MenorDeIdade || !string.IsNullOrWhiteSpace(d.ResponsavelNome))
            linhas.Add(new("Responsável", Ou(Juntar(d.ResponsavelNome, d.ResponsavelParentesco, d.ResponsavelCpf is { Length: > 0 } cpf ? $"CPF {cpf}" : null,
                d.ResponsavelTelefone)), "responsavel"));

        return new FichaImpressa(ficha.PacienteId, d.Nome, linhas, emitidaEm);
    }

    /// <summary>O RG que a importação gravou na observação administrativa ("RG: 12.345.678-9 SSP/RJ"); sem ele, nada.</summary>
    public static string? Rg(string? observacao)
    {
        if (string.IsNullOrWhiteSpace(observacao)) return null;
        var m = RgNaObservacao().Match(observacao);
        return m.Success ? m.Groups[1].Value.Trim() : null;
    }

    /// <summary>O nome da mãe só quando a responsável cadastrada é a mãe; senão, nada.</summary>
    public static string? Mae(string? responsavel, string? parentesco) =>
        !string.IsNullOrWhiteSpace(responsavel) && SemAcento(parentesco) == "mae" ? responsavel.Trim() : null;

    private static string Nascimento(DateOnly? data, int? idade) => data is not { } n
        ? Vazio
        : idade is { } i ? $"{n.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} ({i} {(i == 1 ? "ano" : "anos")})" : n.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string Sexo(SexoDoPaciente sexo) => sexo switch
    {
        SexoDoPaciente.Feminino => "Feminino",
        SexoDoPaciente.Masculino => "Masculino",
        _ => Vazio,
    };

    private static string Carteirinha(CarteirinhaNaFicha c) =>
        c.Validade is { } v ? $"{c.Numero} · validade {v.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}" : c.Numero;

    private static string? Juntar(params string?[] partes)
    {
        var cheias = partes.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()).ToList();
        return cheias.Count == 0 ? null : string.Join(" · ", cheias);
    }

    private static string Ou(string? valor) => string.IsNullOrWhiteSpace(valor) ? Vazio : valor.Trim();

    private static string SemAcento(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return string.Empty;
        var sb = new StringBuilder();
        foreach (var ch in texto.Trim().Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(ch));
        return sb.ToString();
    }

    [GeneratedRegex(@"(?:^|·)\s*RG:\s*([^·\r\n]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RgNaObservacao();
}
