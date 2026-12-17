using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>
/// v121: "Corrigir valor" numa linha do repasse do dia (docs/decisoes/financeiro-repasses.md, item 18). A linha calculada não muda:
/// a diferença para o valor certo vira um <see cref="AjusteDeRepasse"/> com o dia e a linha, motivo obrigatório e trilha no mesmo
/// salvamento. O ajuste entra no cálculo do dia e, com a chave dele, num fechamento só (dia ou mês).
/// </summary>
public sealed partial class ServicoDeRepasses
{
    /// <summary>O recálculo não deu o valor que a tela mostrava: outra pessoa mudou algo (recebimento, regra, outra correção).</summary>
    internal const string FraseLinhaMudou = "O valor desta linha mudou desde que a tela foi aberta: recarregue e confira.";

    public Task<Resultado<Guid>> CorrigirLinhaDoDiaAsync(PedidoDeCorrecaoDoDia pedido, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.FecharRepasses, async () =>
        {
            ArgumentNullException.ThrowIfNull(pedido);
            var profissional = await ObterAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == pedido.ProfissionalId), "Profissional não encontrado: recarregue a tela.", "profissional", ct).ConfigureAwait(false);
            if (pedido.ValorCerto is not { } certo)
            {
                throw new RegraVioladaException("Informe o valor certo da linha.", "valor");
            }

            if (FechamentoDeRepasse.ImpedimentoDoDia(pedido.Dia, Hoje) is { } impedimento)
            {
                throw new RegraVioladaException(impedimento, "dia");
            }

            await RecusarSeJaFechadoAsync(profissional.Id, profissional.Nome, pedido.Dia.Year, pedido.Dia.Month, ct).ConfigureAwait(false);
            var regras = await Dados.ListarAsync(Dados.Ler<RegraDeRepasse>().Where(r => r.ProfissionalId == profissional.Id), ct).ConfigureAwait(false);
            var (calculo, ajustes) = await CalcularDoDiaComAjustesAsync(profissional.Id, pedido.Dia, regras, ct).ConfigureAwait(false);
            var linha = calculo.Producao.FirstOrDefault(l => l.ChaveDeOrigem == pedido.ChaveDaLinha && AjusteDeRepasse.Corrigivel(l.Origem))
                ?? throw new RegraVioladaException("Esta linha não está mais a fechar neste dia: recarregue a tela.", "linha");
            var atual = linha.Valor + ajustes.Where(a => a.ChaveDaLinha == linha.ChaveDeOrigem).Sum(a => a.Valor);
            if (atual != pedido.ValorVisto)
            {
                throw new RegraVioladaException(FraseLinhaMudou, "linha");
            }

            var novo = AjusteDeRepasse.CorrigirLinhaDoDia(profissional.Id, pedido.Dia, linha.ChaveDeOrigem, atual, certo, pedido.Motivo, Autor, Agora);
            Dados.Adicionar(novo);
            Auditar("repasse.ajuste.incluido", nameof(AjusteDeRepasse), novo.Id,
                $"Correção no repasse do dia {pedido.Dia:dd/MM/yyyy} de {profissional.Nome}: {linha.Descricao} de {Moeda(atual)} para {Moeda(certo)} ({Moeda(novo.Valor)})", novo.Motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return novo.Id;
        }, ct);
}
