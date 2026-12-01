using CDML.Aplicacao.Implantacao;

namespace CDML.Web.Contratos;

/// <summary>A prévia na tela, ou a frase de por que não deu para ler.</summary>
public sealed record PreviaDaPlanilhaNaTela(PreviaDaPlanilha? Previa, string? Falha);

/// <summary>O que foi gravado, com a frase para o aviso.</summary>
public sealed record ImportacaoFeita(bool Ok, string Mensagem, IReadOnlyList<LinhaLida> Recusadas);

/// <summary>Cadastros › Importar planilhas: pacientes e tabela do particular, com prévia antes de gravar.</summary>
public interface IImportacaoNaTela
{
    Task<PreviaDaPlanilhaNaTela> PreverAsync(string tipo, string planilha, CancellationToken ct = default);

    [Ligacoes.Grava]   // grava os cadastros importados e devolve o relatório (GravacoesDosContratosTests)
    Task<ImportacaoFeita> ImportarAsync(string tipo, string planilha, CancellationToken ct = default);
}
