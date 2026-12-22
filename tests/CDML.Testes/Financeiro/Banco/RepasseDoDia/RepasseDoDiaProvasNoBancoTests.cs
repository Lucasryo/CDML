using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Financeiro.Banco.RepasseDoDia;

/// <summary>
/// As provas negativas do repasse do dia (item 18 de financeiro-repasses.md): médico sem regra, dia sem valor, o mesmo atendimento
/// duas vezes (no serviço e no banco), dia futuro, sem permissão, e o lote do dia com a chave de idempotência. Nada que é recusado
/// deixa fechamento, conta ou trilha. Serviço real, PostgreSQL de verdade, dados inventados; hoje é 12/11/2026.
/// </summary>
public class RepasseDoDiaProvasNoBancoTests
{
    private const string SemValorNoDia = "Não há valor de repasse a fechar neste dia.";
    private static readonly DateOnly Hoje = CenarioDoRepasseDoDia.Hoje;

    /// <summary>Nenhum fechamento, nenhuma conta de repasse e nenhuma trilha de repasse; com <paramref name="trilhaAntes"/>, nenhuma trilha nova.</summary>
    private static async Task NadaGravadoAsync(CenarioDoRepasseDoDia c, int? trilhaAntes = null)
    {
        (await c.A.Banco().Set<FechamentoDeRepasse>().CountAsync()).Should().Be(0);
        (await c.ContasDeRepasseAsync()).Should().Be(0);
        (await c.A.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao.StartsWith("repasse.") && !r.Acao.StartsWith("repasse.regra."))).Should().Be(0, "recusa não deixa trilha de ato que não houve (a regra do cenário fica)");
        if (trilhaAntes is { } antes)
        {
            (await c.A.Banco().Set<RegistroDeAuditoria>().CountAsync()).Should().Be(antes);
        }
    }

    [FatoComBanco]
    public async Task Medico_sem_regra_fica_de_fora_com_a_frase_e_nada_e_fechado()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        await c.AtendidoEPagoAsync(Hoje, 9, c.SemRegra);
        var trilhaAntes = await c.A.Banco().Set<RegistroDeAuditoria>().CountAsync();

        var previa = (await c.Repasses.CalcularPreviaDoDiaAsync(c.SemRegra, Hoje))!;
        (previa.Total, previa.Situacao, previa.Impedimento).Should().Be((0m, SituacaoDoRepasse.SemValor, SemValorNoDia));
        previa.AFechar.Should().BeEmpty();
        var fora = previa.DeFora.Should().ContainSingle().Subject;
        (fora.DoParticular, fora.MotivoDoParticular, fora.Valor).Should().Be((true, (MotivoDoParticularDeFora?)MotivoDoParticularDeFora.SemRegra, 350m));
        fora.Frase.Should().Contain("sem regra");
        var resumo = await c.Repasses.ResumirDiaAsync(Hoje);
        (resumo.AFechar, resumo.ProfissionaisAFechar).Should().Be((0m, 0));
        resumo.Profissionais.Where(p => p.ProfissionalId == c.SemRegra).Should().OnlyContain(p => p.AFechar == 0m && p.Situacao == SituacaoDoRepasse.SemValor);

        var r = await c.Repasses.FecharDiaAsync(new PedidoDeFechamentoDoDia(c.SemRegra, Hoje, Hoje));

        (r.Sucesso, r.Mensagem).Should().Be((false, SemValorNoDia));
        await NadaGravadoAsync(c, trilhaAntes);
        var lote = await c.Repasses.PreverLoteDoDiaAsync(Hoje);
        lote.DeFora.Should().ContainSingle(f => f.ProfissionalId == c.SemRegra).Which.Motivo.Should().Be(MotivoDeFicarForaDoLote.SemValor);
        lote.Prontos.Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task Dia_sem_valor_e_atendido_sem_pagar_sao_recusados_com_a_frase_do_dia()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();

        var vazio = await c.Repasses.FecharDiaAsync(new PedidoDeFechamentoDoDia(c.Medica, Hoje, Hoje));
        (vazio.Sucesso, vazio.Campo, vazio.Mensagem).Should().Be((false, "dia", SemValorNoDia));
        (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Hoje))!.Impedimento.Should().Be(SemValorNoDia);

        // Atendido e ainda sem pagar: fica de fora (entra no dia em que o paciente pagar), e o dia continua sem valor.
        await c.AtendidoAsync(Hoje, 9);
        var previa = (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Hoje))!;
        previa.Total.Should().Be(0m);
        previa.DeFora.Should().Contain(f => f.MotivoDoParticular == MotivoDoParticularDeFora.AguardandoPagamento);
        (await c.Repasses.FecharDiaAsync(new PedidoDeFechamentoDoDia(c.Medica, Hoje, Hoje))).Mensagem.Should().Be(SemValorNoDia);
        (await c.Repasses.FecharDiaAsync(new PedidoDeFechamentoDoDia(Guid.NewGuid(), Hoje, Hoje))).Motivo.Should().Be(MotivoDaFalha.NaoEncontrado);
        (await c.Repasses.CalcularPreviaDoDiaAsync(Guid.NewGuid(), Hoje)).Should().BeNull();
        await NadaGravadoAsync(c);
    }

    [FatoComBanco]
    public async Task O_mesmo_atendimento_nao_entra_em_dois_fechamentos_nem_pelo_servico_nem_gravado_direto_no_banco()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        var a = c.A;
        await c.AtendidoEPagoAsync(Hoje, 9);
        var f = await c.FecharDiaAsync(Hoje);

        var deNovo = await c.Repasses.FecharDiaAsync(new PedidoDeFechamentoDoDia(c.Medica, Hoje, Hoje));
        (deNovo.Sucesso, deNovo.Mensagem).Should().Be((false, "Não há valor de repasse a fechar neste dia: tudo já foi fechado. O que entrar depois aparece aqui como a fechar."), "o segundo fechamento do dia sem nada novo não tem o que levar");
        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync()).Should().Be(1);
        (await c.ContasDeRepasseAsync()).Should().Be(1);

        // A garantia também está no banco: a mesma chave de origem num segundo fechamento que vale é recusada pelo índice único.
        var repetido = FechamentoDeRepasse.FecharDia(c.Medica, Hoje, new CalculoDeRepasse([], []) { Producao = f.Producao.Select(i => i.ComoLinha()).ToList() }, c.QuemRecebe,
            a.Relogio.Hoje, new Autor(a.Usuario.Id, a.Usuario.Nome), a.Relogio.Agora);
        repetido.LigarAoTitulo(f.TituloId);
        var dados = a.Servico<IDadosDoFinanceiro>();
        dados.Adicionar(repetido);
        var gravar = () => dados.SalvarAsync();
        (await gravar.Should().ThrowAsync<RegistroRepetidoException>()).Which.Indice.Should().Be("IX_ItensDaProducaoNoFechamento_OrigemUmaVez");
        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync()).Should().Be(1);
    }

    [FatoComBanco]
    public async Task Duplo_envio_ao_mesmo_tempo_fecha_o_dia_uma_vez_so_e_gera_uma_conta_so()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        var a = c.A;
        await c.AtendidoEPagoAsync(Hoje, 9);
        var pedido = new PedidoDeFechamentoDoDia(c.Medica, Hoje, Hoje);

        var servicos = Enumerable.Range(0, 4).Select(_ => a.Servico<IServicoDeRepasses>()).ToList(); // um escopo (uma "tela") por envio
        var respostas = await Task.WhenAll(servicos.Select(s => Task.Run(() => s.FecharDiaAsync(pedido))));

        respostas.Count(r => r.Sucesso).Should().Be(1, "só um dos envios fecha");
        respostas.Where(r => !r.Sucesso).Should().OnlyContain(r => r.Motivo != MotivoDaFalha.SemPermissao && !string.IsNullOrWhiteSpace(r.Mensagem));
        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync()).Should().Be(1);
        (await c.ContasDeRepasseAsync()).Should().Be(1);
        (await a.Banco().Set<ItemDaProducaoNoFechamento>().CountAsync()).Should().Be(1);
    }

    /// <summary>
    /// O mês e o dia fechando o mesmo atendimento ao mesmo tempo. O gatilho (só deste banco de teste) segura a gravação dos itens de
    /// quem vai perder: ele já fez o cálculo, o outro grava inteiro, e o índice da chave de origem recusa o primeiro.
    /// </summary>
    [FatoComBanco]
    public Task Mes_e_dia_ao_mesmo_tempo_o_mes_que_chega_depois_recebe_a_frase_do_atendimento_ja_fechado() => MesContraDiaAsync(mesPerde: true);

    [FatoComBanco]
    public Task Mes_e_dia_ao_mesmo_tempo_o_dia_que_chega_depois_recebe_a_frase_do_atendimento_ja_fechado() => MesContraDiaAsync(mesPerde: false);

    private static async Task MesContraDiaAsync(bool mesPerde)
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        var a = c.A;
        await c.AtendidoEPagoAsync(Hoje, 9);
        a.Relogio.Hoje = new DateOnly(2026, 12, 1); // novembro terminou: o mês e o dia 12 podem ser fechados
        var segurado = mesPerde ? "IS NULL" : "IS NOT NULL";
        var gatilho = $"""
            CREATE FUNCTION segurar_itens() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF (SELECT "Dia" FROM cdml."FechamentosDeRepasse" WHERE "Id" = NEW."FechamentoId") {segurado} THEN
                    PERFORM pg_advisory_xact_lock(1209);
                END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER segurar_itens BEFORE INSERT ON cdml."ItensDaProducaoNoFechamento" FOR EACH ROW EXECUTE FUNCTION segurar_itens();
            """;
        await a.Banco().Database.ExecuteSqlRawAsync(gatilho);
        Task<Resultado<Guid>> Mes(IServicoDeRepasses s) => s.FecharAsync(new PedidoDeFechamentoDeRepasse(c.Medica, 2026, 11, a.Relogio.Hoje));
        Task<Resultado<Guid>> Dia(IServicoDeRepasses s) => s.FecharDiaAsync(new PedidoDeFechamentoDoDia(c.Medica, Hoje, a.Relogio.Hoje));
        var (perdedor, vencedor) = (a.Servico<IServicoDeRepasses>(), a.Servico<IServicoDeRepasses>()); // um escopo (uma "tela") por envio

        var trava = a.Banco();
        Task<Resultado<Guid>> atrasado;
        await using (var transacao = await trava.Database.BeginTransactionAsync())
        {
            await trava.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1209)");
            atrasado = Task.Run(() => mesPerde ? Mes(perdedor) : Dia(perdedor));
            var banco = a.Banco();
            for (var i = 0; i < 200 && await banco.Database.SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM pg_locks WHERE locktype = 'advisory' AND objid = 1209 AND NOT granted").SingleAsync() == 0; i++)
            {
                await Task.Delay(50);
            }

            var primeiro = await (mesPerde ? Dia(vencedor) : Mes(vencedor));
            primeiro.Sucesso.Should().BeTrue(primeiro.Mensagem);
            atrasado.IsCompleted.Should().BeFalse("o segundo ainda está gravando quando o primeiro termina");
            await transacao.CommitAsync();
        }

        var segundo = await atrasado;
        (segundo.Sucesso, segundo.Mensagem).Should().Be((false, "Este atendimento já entrou em outro fechamento. Recarregue a tela e confira."));
        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync()).Should().Be(1);
        (await c.ContasDeRepasseAsync()).Should().Be(1);
        (await a.Banco().Set<ItemDaProducaoNoFechamento>().CountAsync()).Should().Be(1);
    }

    [FatoComBanco]
    public async Task Dia_futuro_e_recusado_na_previa_no_fechamento_e_no_lote()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        await c.AtendidoEPagoAsync(Hoje, 9);
        var trilhaAntes = await c.A.Banco().Set<RegistroDeAuditoria>().CountAsync();
        var amanha = Hoje.AddDays(1);
        const string Frase = "O dia 13/11/2026 ainda não chegou: o repasse do dia fecha a partir do próprio dia.";

        (await c.Repasses.ResumirDiaAsync(amanha)).Impedimento.Should().Be(Frase);
        (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, amanha))!.Impedimento.Should().Be(Frase);
        var lote = await c.Repasses.PreverLoteDoDiaAsync(amanha);
        (lote.Impedimento, lote.Dia, lote.Prontos.Count).Should().Be((Frase, (DateOnly?)amanha, 0));

        var r = await c.Repasses.FecharDiaAsync(new PedidoDeFechamentoDoDia(c.Medica, amanha, amanha));
        (r.Sucesso, r.Campo, r.Mensagem).Should().Be((false, "dia", Frase));
        var emLote = await c.Repasses.FecharDiaEmLoteAsync(new PedidoDeFechamentoDoDiaEmLote(amanha, amanha, [c.Medica], Guid.NewGuid(),
            new Dictionary<Guid, decimal> { [c.Medica] = 140m }));
        (emLote.Sucesso, emLote.Mensagem).Should().Be((false, Frase));
        await NadaGravadoAsync(c, trilhaAntes);
    }

    [FatoComBanco]
    public async Task Sem_permissao_de_fechar_repasses_le_mas_nao_fecha_nem_estorna_e_sem_ver_nem_le()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        var a = c.A;
        await c.AtendidoEPagoAsync(Hoje, 9);
        var trilhaAntes = await a.Banco().Set<RegistroDeAuditoria>().CountAsync();
        a.Usuario.EntrarComoFinanceiro();

        (await c.Repasses.ResumirDiaAsync(Hoje)).AFechar.Should().Be(140m, "ler pede só Financeiro.Ver");
        (await c.Repasses.PreverLoteDoDiaAsync(Hoje)).Prontos.Should().ContainSingle();
        var fechar = await c.Repasses.FecharDiaAsync(new PedidoDeFechamentoDoDia(c.Medica, Hoje, Hoje));
        (fechar.Motivo, fechar.Mensagem).Should().Be((MotivoDaFalha.SemPermissao, "Só o perfil Gerente fecha o repasse e gera a conta a pagar."));
        var emLote = await c.Repasses.FecharDiaEmLoteAsync(new PedidoDeFechamentoDoDiaEmLote(Hoje, Hoje, [c.Medica], Guid.NewGuid(), new Dictionary<Guid, decimal> { [c.Medica] = 140m }));
        emLote.Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        await NadaGravadoAsync(c, trilhaAntes);

        c.VoltarAGestora();
        var f = await c.FecharDiaAsync(Hoje);
        a.Usuario.EntrarComoFinanceiro();
        (await c.Repasses.EstornarFechamentoAsync(f.Id, "Quem não é a gestora")).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        (await a.Banco().Set<FechamentoDeRepasse>().SingleAsync()).Vigente.Should().BeTrue();

        a.Usuario.Entrar("Pessoa Sem Financeiro", []);
        await FluentActions.Awaiting(() => c.Repasses.ResumirDiaAsync(Hoje)).Should().ThrowAsync<UnauthorizedAccessException>();
        await FluentActions.Awaiting(() => c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Hoje)).Should().ThrowAsync<UnauthorizedAccessException>();
        await FluentActions.Awaiting(() => c.Repasses.PreverLoteDoDiaAsync(Hoje)).Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [FatoComBanco]
    public async Task Lote_do_dia_fecha_os_prontos_repetir_a_chave_nao_duplica_e_o_que_entra_depois_vai_noutro_lote()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        var a = c.A;
        await c.AtendidoEPagoAsync(Hoje, 9);
        await c.AtendidoEPagoAsync(Hoje, 10, c.SemRegra);

        var previa = await c.Repasses.PreverLoteDoDiaAsync(Hoje);
        (previa.Dia, previa.Impedimento, previa.Total).Should().Be(((DateOnly?)Hoje, (string?)null, 140m));
        previa.Prontos.Select(p => (p.ProfissionalId, p.Valor)).Should().Equal((c.Medica, 140m));
        previa.DeFora.Select(f => (f.ProfissionalId, f.Motivo)).Should().Equal((c.SemRegra, MotivoDeFicarForaDoLote.SemValor));

        var semVencimento = await c.Repasses.FecharDiaEmLoteAsync(new PedidoDeFechamentoDoDiaEmLote(Hoje, null, [c.Medica], Guid.NewGuid()));
        (semVencimento.Sucesso, semVencimento.Campo).Should().Be((false, "vencimento"));
        var mudou = await c.Repasses.FecharDiaEmLoteAsync(new PedidoDeFechamentoDoDiaEmLote(Hoje, Hoje, [c.Medica], Guid.NewGuid(), new Dictionary<Guid, decimal> { [c.Medica] = 100m }));
        mudou.Valor!.Itens.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Desfecho = DesfechoNoLote.Recusado, Frase = PedidoDeFechamentoEmLote.FraseValorMudou });
        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync()).Should().Be(0);

        var pedido = new PedidoDeFechamentoDoDiaEmLote(Hoje, Hoje, previa.Prontos.Select(p => p.ProfissionalId).ToList(), Guid.NewGuid(),
            previa.Prontos.ToDictionary(p => p.ProfissionalId, p => p.Valor));
        var r = await c.Repasses.FecharDiaEmLoteAsync(pedido);

        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.Dia.Should().Be(Hoje);
        r.Valor.Itens.Select(i => (i.ProfissionalId, i.Desfecho, i.Valor)).Should().Equal((c.Medica, DesfechoNoLote.Fechado, 140m));
        var f = await a.Banco().Set<FechamentoDeRepasse>().SingleAsync();
        (f.Id, f.Dia, f.Total).Should().Be((r.Valor.Itens[0].FechamentoId!.Value, (DateOnly?)Hoje, 140m));
        (await a.Banco().Set<Titulo>().SingleAsync(t => t.Id == f.TituloId)).ChaveDeOrigem.Should().Be(CenarioDoRepasseDoDia.ChaveDoDia(c.Medica, Hoje, f.Id));

        // O mesmo pedido de novo (duplo envio, resposta perdida): o mesmo resultado, nada gravado de novo.
        var trilhaAntes = await a.Banco().Set<RegistroDeAuditoria>().CountAsync();
        var deNovo = await c.Repasses.FecharDiaEmLoteAsync(pedido);
        deNovo.Sucesso.Should().BeTrue(deNovo.Mensagem);
        deNovo.Valor!.Itens.Should().BeEquivalentTo(r.Valor.Itens);
        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync()).Should().Be(1);
        (await c.ContasDeRepasseAsync()).Should().Be(1);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync()).Should().Be(trilhaAntes);

        // Entrou mais um paciente: a prévia do lote mostra só o novo, e outro lote (outra chave) fecha só ele.
        a.Relogio.Hora = new TimeOnly(15, 0);
        await c.AtendidoEPagoAsync(Hoje, 14);
        var depois = await c.Repasses.PreverLoteDoDiaAsync(Hoje);
        depois.Prontos.Select(p => (p.ProfissionalId, p.Valor)).Should().Equal((c.Medica, 140m));
        var outro = await c.Repasses.FecharDiaEmLoteAsync(new PedidoDeFechamentoDoDiaEmLote(Hoje, Hoje, [c.Medica], Guid.NewGuid(),
            new Dictionary<Guid, decimal> { [c.Medica] = 140m }));
        outro.Valor!.Itens.Should().ContainSingle().Which.Desfecho.Should().Be(DesfechoNoLote.Fechado);
        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync(x => x.Dia == Hoje && x.EstornadoEm == null)).Should().Be(2);
        (await c.ContasDeRepasseAsync()).Should().Be(2);
    }
}
