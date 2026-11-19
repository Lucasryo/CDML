using CDML.Aplicacao.Implantacao;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>A importação por planilha sobre o serviço. Só traduz: <c>tipo</c> é "pacientes" ou "precos".</summary>
public sealed class ImportacaoSobreOMotor(IImportacaoPorPlanilha servico) : IImportacaoNaTela
{
    public const string Pacientes = "pacientes";
    public const string Precos = "precos";

    public async Task<PreviaDaPlanilhaNaTela> PreverAsync(string tipo, string planilha, CancellationToken ct = default)
    {
        try
        {
            var p = tipo == Precos ? await servico.PreverPrecosAsync(planilha, ct) : await servico.PreverPacientesAsync(planilha, ct);
            return new PreviaDaPlanilhaNaTela(p, null);
        }
        catch (UnauthorizedAccessException ex)
        {
            return new PreviaDaPlanilhaNaTela(null, ex.Message);
        }
    }

    public async Task<ImportacaoFeita> ImportarAsync(string tipo, string planilha, CancellationToken ct = default)
    {
        try
        {
            var r = tipo == Precos ? await servico.ImportarPrecosAsync(planilha, ct) : await servico.ImportarPacientesAsync(planilha, ct);
            var coisa = tipo == Precos ? ("preço", "preços") : ("paciente", "pacientes");
            var frase = $"{Design.Formato.Quantos(r.Gravadas, coisa.Item1, coisa.Item2)} importado{(r.Gravadas == 1 ? "" : "s")}."
                + (r.Recusadas.Count > 0 ? $" {Design.Formato.Quantos(r.Recusadas.Count, "linha ficou", "linhas ficaram")} de fora: veja o motivo na lista." : string.Empty);
            return new ImportacaoFeita(r.Gravadas > 0, frase, r.Recusadas);
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ImportacaoFeita(false, ex.Message, []);
        }
    }
}
