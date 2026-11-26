using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using CDML.Web.Previa;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Telas.Financeiro;

/// <summary>
/// O que as telas do particular leem: o dia no balcão (Início) e os indicadores (Análise). Os registros são os da aplicação
/// (<see cref="DiaDoParticular"/>, <see cref="IndicadoresDoParticular"/>): a tela só desenha, nada é calculado aqui.
/// </summary>
public interface IInicioDoParticular
{
    Task<DiaDoParticular> DiaAsync(CancellationToken ct = default);

    Task<IndicadoresDoParticular> IndicadoresAsync(DateOnly inicio, DateOnly fim, CancellationToken ct = default);
}

/// <summary>Sobre o motor: só repassa ILeiturasDoParticular.</summary>
public sealed class InicioDoParticularSobreOMotor(ILeiturasDoParticular leituras) : IInicioDoParticular
{
    public Task<DiaDoParticular> DiaAsync(CancellationToken ct = default) => leituras.DiaAsync(null, ct);

    public Task<IndicadoresDoParticular> IndicadoresAsync(DateOnly inicio, DateOnly fim, CancellationToken ct = default) => leituras.IndicadoresAsync(inicio, fim, ct);
}

/// <summary>
/// A prévia (dados fictícios): o recebido no balcão é o "Entrou" da tela Entradas e saídas da prévia (o mesmo motor, caixa simples);
/// os atendimentos do dia vêm da Recepção do dia da prévia (os
/// particulares, como no sistema real), para os números baterem com a recepção (B4); o a receber do particular e dos convênios
/// vem dos títulos fictícios do banco da prévia, para bater com Contas a receber.
/// </summary>
public sealed class InicioDoParticularDaPrevia(BancoDaPrevia b, IRelogio relogio, IAgendaNaTela agenda, CDML.Web.Contratos.IEntradasESaidasNaTela entradas) : IInicioDoParticular
{
    private static readonly (string Nome, int Peso)[] Profissionais = [("Dra. Ana Exemplo", 5), ("Dr. Bruno Exemplo", 4), ("Dra. Carla Exemplo", 3)];

    /// <summary>O valor da consulta na tabela fictícia da prévia, para o "em aberto" (a prévia não guarda o valor por horário).</summary>
    private const decimal ConsultaDaPrevia = 180m;

    public async Task<DiaDoParticular> DiaAsync(CancellationToken ct = default)
    {
        var hoje = relogio.Hoje;
        // B4: a mesma fonte da Recepção do dia; só o particular, sem os cancelados (a regra do AtendimentosDoDia real).
        var doDia = (await agenda.FilaAsync(hoje, ct)).Itens.Where(x => x.Particular && x.Situacao != CDML.Dominio.Recepcao.SituacaoDoAgendamento.Cancelado).ToList();
        var emAberto = doDia.Count(x => !x.Pago && x.Situacao is CDML.Dominio.Recepcao.SituacaoDoAgendamento.Chegou
            or CDML.Dominio.Recepcao.SituacaoDoAgendamento.EmAtendimento or CDML.Dominio.Recepcao.SituacaoDoAgendamento.Atendido);
        var atendimentos = new AtendimentosDoDia(doDia.Count,
            doDia.Count(x => x.Situacao == CDML.Dominio.Recepcao.SituacaoDoAgendamento.Atendido),
            doDia.Count(x => x.Pago),
            emAberto,
            doDia.Count(x => x.Situacao == CDML.Dominio.Recepcao.SituacaoDoAgendamento.Faltou),
            doDia.Count(x => x.Aberto),
            emAberto * ConsultaDaPrevia,
            Aguardando: doDia.Count(x => x.Situacao == CDML.Dominio.Recepcao.SituacaoDoAgendamento.Chegou),
            EmAtendimento: doDia.Count(x => x.Situacao == CDML.Dominio.Recepcao.SituacaoDoAgendamento.EmAtendimento));
        RecebidoNoDia recebido;
        try
        {
            var dia = await entradas.DiaAsync(new CDML.Aplicacao.Recepcao.FiltroDoDia(hoje), ct);
            decimal De(FormaNoBalcao f) => dia.PorForma.Where(x => x.Forma == f).Sum(x => x.Entrou);
            recebido = new RecebidoNoDia(dia.Entrou, De(FormaNoBalcao.Dinheiro), De(FormaNoBalcao.Pix), De(FormaNoBalcao.CartaoDeDebito) + De(FormaNoBalcao.CartaoDeCredito),
                De(FormaNoBalcao.CartaoDeDebito), De(FormaNoBalcao.CartaoDeCredito),
                dia.Lancamentos.Where(l => l.Tipo == CDML.Aplicacao.Recepcao.TipoDoLancamentoDoDia.Entrada && l.Situacao != CDML.Aplicacao.Recepcao.SituacaoDoLancamento.Estornado)
                    .Select(l => l.Id).Distinct().Count());
        }
        catch (UnauthorizedAccessException)
        {
            recebido = new RecebidoNoDia(0m, 0m, 0m, 0m, 0m, 0m, 0); // quem não vê dinheiro do balcão não vê o recebido
        }

        TotalComQuantidade Total(IEnumerable<TituloAReceber> t)
        {
            var l = t.ToList();
            return new TotalComQuantidade(l.Sum(x => x.Saldo), l.Count, l.Count == 0 ? null : l.Min(x => x.Vencimento));
        }

        lock (b.Trava)
        {
            var abertos = b.Titulos.Where(t => t.Saldo > 0).ToList();
            var particular = abertos.Where(t => t.Origem == OrigemDoTitulo.Particular).ToList();
            var aReceber = new AReceberDoParticular(Total(particular), Total(particular.Where(t => t.Vencimento < hoje)),
                Total(particular.Where(t => t.Vencimento >= hoje && t.Vencimento <= hoje.AddDays(7))), particular.Select(t => t.Devedor).Distinct().Count());
            var abertoEm = new DateTimeOffset(hoje.ToDateTime(new TimeOnly(10, 58)), TimeSpan.Zero);
            var dia = new DiaDoParticular(
                hoje,
                recebido,
                new CaixasDoDia([new CaixaNoDia(Guid.Parse("7d3c0b2e-1a40-4c0e-9c55-000000000001"), "Gaveta da recepção", true, "Joana Exemplo", abertoEm, null)], 1),
                atendimentos,
                aReceber,
                Total(abertos.Where(t => t.Origem == OrigemDoTitulo.Convenio)));
            return dia;
        }
    }

    public Task<IndicadoresDoParticular> IndicadoresAsync(DateOnly inicio, DateOnly fim, CancellationToken ct = default)
    {
        if (fim < inicio)
        {
            (inicio, fim) = (fim, inicio);
        }

        // Dias úteis com movimento fixo e determinado pelo número do dia (sem sorteio): a prévia não muda a cada abertura.
        var dias = new List<DiaNoPeriodo>();
        for (var d = inicio; d <= fim && d <= relogio.Hoje; d = d.AddDays(1))
        {
            var util = d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
            var atendidos = util ? 12 + (d.Day % 5) : 0;
            var faltas = util ? d.Day % 3 : 0;
            dias.Add(new DiaNoPeriodo(d, atendidos, faltas, atendidos * 265m));
        }

        var totalAtendidos = dias.Sum(x => x.Atendimentos);
        var totalFaltas = dias.Sum(x => x.Faltas);
        var recebido = dias.Sum(x => x.Recebido);
        var pesoTotal = Profissionais.Sum(p => p.Peso);
        var porProfissional = Profissionais.Select((p, i) =>
        {
            // O primeiro fica com o resto da divisão: a soma por profissional bate com o total.
            var at = (totalAtendidos * p.Peso / pesoTotal) + (i == 0 ? totalAtendidos - Profissionais.Sum(q => totalAtendidos * q.Peso / pesoTotal) : 0);
            var fa = (totalFaltas * p.Peso / pesoTotal) + (i == 0 ? totalFaltas - Profissionais.Sum(q => totalFaltas * q.Peso / pesoTotal) : 0);
            return new ProfissionalNoPeriodo(Guid.Parse($"5b1e0c2a-0000-4000-8000-00000000000{i + 1}"), p.Nome, at, fa, at * 265m);
        }).ToList();
        return Task.FromResult(new IndicadoresDoParticular(inicio, fim, recebido, totalAtendidos, totalAtendidos == 0 ? null : 265m,
            totalAtendidos, totalFaltas, totalAtendidos + totalFaltas == 0 ? null : Math.Round(totalFaltas * 100m / (totalAtendidos + totalFaltas), 1, MidpointRounding.AwayFromZero),
            porProfissional, dias));
    }
}
