using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// v113.3 (defeito da produção, 05/12/2026): o atendimento particular que troca de TABELA depois da chegada, pela correção do gerente
/// (particular ↔ convênio sem ANS, ou de um sem ANS para outro). O dinheiro segue a regra única da troca (<see cref="AcertarAsync"/>):
/// a conta que já existe vai ao preço da tabela nova, uma só; paga e o novo é maior, fica a diferença a receber; paga e o novo é
/// menor, a tela diz quanto devolver e nada se devolve sozinho.
/// </summary>
public sealed partial class ServicoDaTrocaDeAtendimento
{
    public const string OrigemDaTabela = "Troca de tabela";

    /// <summary>A frase da recusa: já pago e a tabela nova não tem preço para o atendimento.</summary>
    public static string FraseSemPrecoComPagamento(string tabela) =>
        $"{tabela} não tem preço para este atendimento em Serviços e preços, e ele já foi pago: cadastre o preço nessa tabela antes de trocar, ou estorne o recebimento no caixa.";

    /// <summary>
    /// Chame DEPOIS de trocar a tabela no agendamento e antes do salvar do ato (quem chama salva). Devolve a frase do que aconteceu
    /// com a conta, para a tela e a trilha. Recebimento e caixa já lançados não mudam aqui.
    /// </summary>
    /// <param name="tabela">O nome da tabela nova, para a frase da recusa ("A tabela do particular", ou o nome do convênio sem ANS).</param>
    internal async Task<string> AcertarATabelaSemSalvarAsync(Agendamento a, string tabela, string motivo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(a);
        var titulo = await TituloAsync(a.Id, rastrear: true, ct).ConfigureAwait(false);
        var novo = await ValorDaTabelaAsync(a, ct).ConfigureAwait(false);
        var pago = titulo?.Parcelas.Sum(p => p.ValorBaixado) ?? 0m;
        var recebido = pago > 0m || await Dados.ExisteAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => r.AgendamentoId == a.Id && r.EstornadoEm == null), ct).ConfigureAwait(false);
        if (novo is null && recebido) throw new RegraVioladaException(FraseSemPrecoComPagamento(tabela), "convenio");
        if (titulo is null)
        {
            // Sem conta (marcado sem preço, ou a conta saiu): entra pela tabela nova, com as travas de sempre (pagamento no balcão, chave única).
            var conta = await ContaDoAgendamento.LancarNaCorrecaoSemSalvarAsync(Dados, a, Autor, Agora, Hoje, Trilha, motivo, ct).ConfigureAwait(false);
            return conta is not null ? $"A conta a receber entrou por {Moeda(conta.ValorTotal)}."
                : novo is { } preco ? $"O preço nessa tabela é {Moeda(preco)}. A conta a receber não foi lançada aqui: o balcão cobra."
                : "Sem preço nessa tabela: o balcão cobra pelo valor informado.";
        }

        var p = await AcertarAsync(a, titulo, novo, $"{OrigemDaTabela}: {motivo}", OrigemDaTabela, gravar: true, ct).ConfigureAwait(false);
        if (titulo.CanceladoEm is null)
        {
            // Também com o preço igual (o AcertarAsync só redescreve quando o valor muda): a conta passa a dizer a tabela nova.
            titulo.DefinirDescricao(ContaDoAgendamento.Referente(a, await ContaDoAgendamento.PrecoAsync(Dados, a, ct).ConfigureAwait(false),
                await ContaDoAgendamento.NomeDoProfissionalAsync(Dados, a.ProfissionalId, ct).ConfigureAwait(false)), titulo.Documento);
        }

        return p.ADevolver > 0 ? $"Já recebido {Moeda(p.Pago)} e o preço novo é {Moeda(p.ValorPara ?? 0m)}: devolver {Moeda(p.ADevolver)} ao paciente. Nada foi devolvido sozinho: registre a devolução no caixa."
            : p.Pago > 0 && p.AReceber > 0 ? $"Já recebido {Moeda(p.Pago)} e o preço novo é {Moeda(p.ValorPara ?? 0m)}: falta receber {Moeda(p.AReceber)}."
            : p.Pago > 0 ? $"Já recebido {Moeda(p.Pago)}, e o preço novo é o mesmo: nada a acertar."
            : p.ValorPara is not { } valor ? "Sem preço nessa tabela: a conta a receber saiu e o balcão cobra pelo valor informado."
            : p.ValorDe == valor ? $"A conta a receber continua em {Moeda(valor)}."
            : $"A conta a receber foi de {Moeda(p.ValorDe ?? 0m)} para {Moeda(valor)}.";
    }
}
