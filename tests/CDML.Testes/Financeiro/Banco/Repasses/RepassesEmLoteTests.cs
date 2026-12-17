using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// Fechar os repasses do mês em lote (docs/decisoes/repasses-em-lote.md) sobre PostgreSQL de verdade: a prévia diz quem entra e
/// quem fica de fora (e por quê) antes de gravar; o lote fecha cada um pelo mesmo fechamento do individual (mesmos valores, conta
/// a pagar e trilha no mesmo salvamento); o mesmo pedido repetido não fecha duas vezes. Dados inventados; hoje é 12/11/2026.
/// </summary>
public class RepassesEmLoteTests
{
    private const string Consulta = "10101012";
    private static readonly DateOnly Vencimento = new(2026, 11, 25);

    private static readonly ProfissionalDaGuia Ana = new("Dra. Ana Lote Fictícia", "CRM", "710001", "SP", "225125");
    private static readonly ProfissionalDaGuia Bruno = new("Dr. Bruno Lote Fictício", "CRM", "710002", "SP", "225125");
    private static readonly ProfissionalDaGuia Caio = new("Dr. Caio Sem Cadastro", "CRM", "710003", "SP", "225125");
    private static readonly ProfissionalDaGuia Davi = new("Dr. Davi Sem Regra", "CRM", "710004", "SP", "225125");

    private sealed record Cenario(AmbienteComBanco A, Guid Convenio, Guid Paciente, Guid Ana, Guid Bruno, Guid Caio, Guid Davi);

    /// <summary>
    /// Quatro profissionais com uma consulta (R$ 150,00) baixada em outubro: Ana (60%), Bruno (50%) e Caio (40%) prontos, Caio ainda sem
    /// cadastro para pagamento (o lote cria e liga); Davi sem regra.
    /// </summary>
    private static async Task<Cenario> OutubroAsync()
    {
        var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var paciente = await a.ContraparteAsync("Paciente Teste Lote");
        var convenio = await a.Servico<IServicoDeConvenios>().CriarAsync(
            new DadosDoConvenioDeFaturamento(await a.ContraparteAsync("Convênio Lote Fictício", TipoDeContraparte.Convenio), "123456", await a.CategoriaAsync("1.03")));
        convenio.Sucesso.Should().BeTrue(convenio.Mensagem);
        (await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(convenio.Valor, Consulta, "Consulta em consultório", 150m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        await a.EspecialidadesDoCatalogoAsync();

        async Task<Guid> ProfissionalAsync(ProfissionalDaGuia p, bool ligado)
        {
            var quem = ligado ? await a.ContraparteAsync(p.Nome, TipoDeContraparte.Profissional) : (Guid?)null;
            var r = await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(
                new DadosDoProfissional(p.Nome, p.Conselho, p.NumeroNoConselho, p.UfDoConselho, p.Cbo, "Clínica geral", quem));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            return r.Valor;
        }

        var c = new Cenario(a, convenio.Valor, paciente, await ProfissionalAsync(Ana, true), await ProfissionalAsync(Bruno, true), await ProfissionalAsync(Caio, false),
            await ProfissionalAsync(Davi, true));
        await RegraAsync(c, c.Ana, 60m);
        await RegraAsync(c, c.Bruno, 50m);
        await RegraAsync(c, c.Caio, 40m);
        var portal = 0;
        foreach (var p in new[] { Ana, Bruno, Caio, Davi })
        {
            var guia = await a.Servico<IServicoDeGuias>().CriarAsync(new DadosDaGuia(TipoDeGuia.Consulta, c.Convenio, c.Paciente, "Paciente Teste Lote", "0001234500", new DateOnly(2027, 6, 30),
                new DateOnly(2026, 10, 5), p, null, null, [(Consulta, null, 1)], null, TipoDeConsulta.Primeira));
            guia.Sucesso.Should().BeTrue(guia.Mensagem);
            (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(guia.Valor)).Sucesso.Should().BeTrue();
            (await a.Servico<IServicoDeGuias>().BaixarAsync(new LoteDeBaixa(new DateOnly(2026, 10, 20), [new BaixaDeGuia(guia.Valor, $"L-{++portal}")]))).Sucesso.Should().BeTrue();
        }

        return c;
    }

    private static async Task RegraAsync(Cenario c, Guid profissional, decimal percentual)
    {
        var r = await c.A.Servico<IServicoDeRepasses>().IncluirRegraAsync(new NovaRegraDeRepasse(profissional, null, null, TipoDeRepasse.Percentual, percentual, BaseDoRepasse.Faturado,
            new DateOnly(2026, 1, 1), OrigemDaRegra.Convenio));
        r.Sucesso.Should().BeTrue(r.Mensagem);
    }

    [FatoComBanco]
    public async Task Lote_desligado_a_previa_diz_o_impedimento_e_o_lote_recusa_sem_gravar()
    {
        // Recurso "repasses-em-lote" (v115): a tela esconde o botão; o motor confere de novo, sem gravar nada.
        var c = await OutubroAsync();
        await using var a = c.A;
        await a.Usuario.ComAsync(CDML.Dominio.Acesso.PermissoesDoAcesso.ConfigurarRecursos, async () =>
            (await a.Servico<CDML.Aplicacao.Recursos.IAdministracaoDeRecursos>().MudarAsync(new CDML.Aplicacao.Recursos.MudancaPedida(
                CDML.Dominio.Recursos.RecursosDoFinanceiro.RepassesEmLote, CDML.Dominio.Recursos.EscopoDoRecurso.Ambiente, "Production", false, "Teste do lote"))).Sucesso
                .Should().BeTrue());
        var fechamentosAntes = await a.Banco().Set<FechamentoDeRepasse>().CountAsync();

        var previa = await a.Servico<IServicoDeRepasses>().PreverLoteAsync(2026, 10);
        (previa.Impedimento, previa.Prontos.Count).Should().Be((CDML.Aplicacao.Financeiro.Servicos.ServicoDeRepasses.FraseLoteDesligado, 0));
        var r = await a.Servico<IServicoDeRepasses>().FecharEmLoteAsync(new PedidoDeFechamentoEmLote(2026, 10, Vencimento, [c.Ana], Guid.NewGuid()));
        (r.Sucesso, r.Mensagem).Should().Be((false, CDML.Aplicacao.Financeiro.Servicos.ServicoDeRepasses.FraseLoteDesligado));
        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync()).Should().Be(fechamentosAntes, "desligado, nada é gravado");
    }

    [FatoComBanco]
    public async Task Previa_diz_quem_entra_com_o_valor_e_quem_fica_de_fora_com_o_motivo_antes_de_gravar()
    {
        var c = await OutubroAsync();
        await using var a = c.A;
        var trilhaAntes = await a.Banco().Set<RegistroDeAuditoria>().CountAsync();

        var previa = await a.Servico<IServicoDeRepasses>().PreverLoteAsync(2026, 10);

        previa.Impedimento.Should().BeNull();
        previa.Prontos.Select(p => (p.ProfissionalId, p.Valor)).Should().BeEquivalentTo([(c.Ana, 90m), (c.Bruno, 75m), (c.Caio, 60m)]);
        previa.Total.Should().Be(225m);
        previa.DeFora.Select(f => (f.ProfissionalId, f.Motivo, f.Valor)).Should().Equal((c.Davi, MotivoDeFicarForaDoLote.SemValor, 0m));
        previa.DeFora[0].Frase.Should().Be("Sem valor a fechar: 1 atendimento sem regra de repasse. Cadastre a regra no profissional (Equipe › Valores e repasse).");
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync()).Should().Be(trilhaAntes, "a prévia não grava nada");

        // Os números são os da prévia individual: a mesma conta, num lugar só.
        foreach (var p in previa.Prontos)
        {
            (await a.Servico<IServicoDeRepasses>().CalcularPreviaAsync(p.ProfissionalId, 2026, 10))!.Total.Should().Be(p.Valor);
        }

        // Mês que não terminou: nada fecha, e a prévia diz por quê.
        var novembro = await a.Servico<IServicoDeRepasses>().PreverLoteAsync(2026, 11);
        novembro.Impedimento.Should().StartWith("Novembro de 2026 ainda não terminou");
        novembro.Prontos.Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task Lote_fecha_os_prontos_com_os_valores_do_individual_conta_a_pagar_e_trilha_e_repetir_a_chave_nao_duplica()
    {
        var c = await OutubroAsync();
        await using var a = c.A;
        var previa = await a.Servico<IServicoDeRepasses>().PreverLoteAsync(2026, 10);
        var chave = Guid.NewGuid();
        var pedido = new PedidoDeFechamentoEmLote(2026, 10, Vencimento, previa.Prontos.Select(p => p.ProfissionalId).ToList(), chave,
            previa.Prontos.ToDictionary(p => p.ProfissionalId, p => p.Valor));

        var r = await a.Servico<IServicoDeRepasses>().FecharEmLoteAsync(pedido);

        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.Itens.Select(i => (i.ProfissionalId, i.Desfecho, i.Valor)).Should().BeEquivalentTo([(c.Ana, DesfechoNoLote.Fechado, 90m), (c.Bruno, DesfechoNoLote.Fechado, 75m), (c.Caio, DesfechoNoLote.Fechado, 60m)]);
        (r.Valor!.Fechados, r.Valor.TotalFechado, r.Valor.Recusados).Should().Be((3, 225m, 0));
        r.Valor!.Itens.Single(i => i.ProfissionalId == c.Ana).Frase.Should().Be("Fechado: conta a pagar de R$ 90,00 gerada.");

        var fechamentos = await a.Banco().Set<FechamentoDeRepasse>().ToListAsync();
        fechamentos.Select(f => (f.ProfissionalId, f.Total, f.FechadoPorNome, f.FechadoPorId)).Should().BeEquivalentTo(
            [(c.Ana, 90m, "Renata Gestora", a.Usuario.Id), (c.Bruno, 75m, "Renata Gestora", a.Usuario.Id), (c.Caio, 60m, "Renata Gestora", a.Usuario.Id)]);
        r.Valor!.Itens.Select(i => i.FechamentoId).Should().BeEquivalentTo(fechamentos.Select(f => (Guid?)f.Id));
        var titulos = await a.Banco().Set<Titulo>().Where(t => t.Origem == OrigemDoTitulo.Repasse).ToListAsync();
        titulos.Select(t => (t.Descricao, t.ValorTotal, t.CriadoPorNome)).Should().BeEquivalentTo(
        [
            ("Repasse de outubro de 2026 · Dra. Ana Lote Fictícia", 90m, "Renata Gestora"),
            ("Repasse de outubro de 2026 · Dr. Bruno Lote Fictício", 75m, "Renata Gestora"),
            ("Repasse de outubro de 2026 · Dr. Caio Sem Cadastro", 60m, "Renata Gestora"),
        ]);
        titulos.Should().OnlyContain(t => fechamentos.Any(f => f.TituloId == t.Id));

        // A trilha de cada fechamento, no mesmo salvamento: o fechado, a conta lançada e a linha do lote (com a chave).
        foreach (var f in fechamentos)
        {
            var trilha = await a.Banco().Set<RegistroDeAuditoria>().Where(t => t.EntidadeId == f.Id || t.EntidadeId == f.TituloId).OrderBy(t => t.Id).ToListAsync();
            trilha.Select(t => t.Acao).Should().Equal("repasse.fechado", "titulo.lancado", "repasse.fechado.em.lote");
            trilha.Should().OnlyContain(t => t.UsuarioId == a.Usuario.Id && t.UsuarioNome == "Renata Gestora");
            trilha[2].Motivo.Should().Be($"lote:{chave:N}");
            trilha[2].Resumo.Should().EndWith("fechado no lote (3 profissionais confirmados)");
        }

        // Caio não tinha cadastro para pagamento: o lote criou um, ligou e deixou a trilha, no mesmo salvamento.
        var cadastroDoCaio = await a.Banco().Set<Contraparte>().SingleAsync(x => x.Tipo == TipoDeContraparte.Profissional && x.Nome == Caio.Nome);
        (await a.Banco().Set<ProfissionalDaClinica>().SingleAsync(p => p.Id == c.Caio)).ContraparteId.Should().Be(cadastroDoCaio.Id);
        titulos.Single(t => t.ValorTotal == 60m).ContraparteId.Should().Be(cadastroDoCaio.Id);
        (await a.Banco().Set<RegistroDeAuditoria>().SingleAsync(t => t.EntidadeId == cadastroDoCaio.Id)).Resumo
            .Should().Be("Cadastro para pagamento de Dr. Caio Sem Cadastro criado pelo fechamento por Renata Gestora");

        // O mesmo pedido de novo (duplo envio, resposta perdida): o mesmo resultado, nada gravado de novo.
        var trilhaAntes = await a.Banco().Set<RegistroDeAuditoria>().CountAsync();
        var deNovo = await a.Servico<IServicoDeRepasses>().FecharEmLoteAsync(pedido);
        deNovo.Sucesso.Should().BeTrue(deNovo.Mensagem);
        deNovo.Valor!.Itens.Should().BeEquivalentTo(r.Valor!.Itens);
        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync()).Should().Be(3);
        (await a.Banco().Set<Titulo>().CountAsync(t => t.Origem == OrigemDoTitulo.Repasse)).Should().Be(3);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync()).Should().Be(trilhaAntes);

        // Outra chave (outro lote): quem já estava fechado volta como "já estava fechado", sem gravar.
        var outro = await a.Servico<IServicoDeRepasses>().FecharEmLoteAsync(pedido with { ChaveDeIdempotencia = Guid.NewGuid() });
        outro.Valor!.Itens.Should().OnlyContain(i => i.Desfecho == DesfechoNoLote.JaFechado);
        outro.Valor!.Itens[0].Frase.Should().Be("Já estava fechado por Renata Gestora em 12/11/2026: este lote não mexeu nele.");
        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync()).Should().Be(3);

        // Depois do lote, a prévia mostra os dois como já fechados e não sobra ninguém pronto.
        var depois = await a.Servico<IServicoDeRepasses>().PreverLoteAsync(2026, 10);
        depois.Prontos.Should().BeEmpty();
        depois.DeFora.Where(f => f.Motivo == MotivoDeFicarForaDoLote.JaFechado).Select(f => f.ProfissionalId).Should().BeEquivalentTo([c.Ana, c.Bruno, c.Caio]);
        depois.DeFora.First(f => f.Motivo == MotivoDeFicarForaDoLote.JaFechado).Frase.Should().Be("Já fechado por Renata Gestora em 12/11/2026. A conta a pagar está em Contas a pagar.");
    }

    [FatoComBanco]
    public async Task Lote_que_inclui_quem_nao_esta_pronto_fecha_os_outros_e_diz_por_que_aquele_nao_entrou()
    {
        var c = await OutubroAsync();
        await using var a = c.A;
        var cadastroDoBruno = (await a.Banco().Set<ProfissionalDaClinica>().SingleAsync(p => p.Id == c.Bruno)).ContraparteId!.Value;
        (await a.Servico<IServicoDeContrapartes>().DefinirAtivaAsync(cadastroDoBruno, false)).Sucesso.Should().BeTrue();
        const string desativado = "O cadastro de Dr. Bruno Lote Fictício para pagamento está desativado: reative em Configuração › Financeiro: cadastros › aba Clientes e fornecedores.";

        var previa = await a.Servico<IServicoDeRepasses>().PreverLoteAsync(2026, 10);
        previa.Prontos.Select(p => p.ProfissionalId).Should().BeEquivalentTo([c.Ana, c.Caio]);
        previa.DeFora.Single(f => f.ProfissionalId == c.Bruno).Should().BeEquivalentTo(new { Motivo = MotivoDeFicarForaDoLote.CadastroDesativado, Frase = desativado });

        var r = await a.Servico<IServicoDeRepasses>().FecharEmLoteAsync(new PedidoDeFechamentoEmLote(2026, 10, Vencimento, [c.Ana, c.Bruno, c.Davi], Guid.NewGuid(),
            new Dictionary<Guid, decimal> { [c.Ana] = 90m, [c.Bruno] = 75m, [c.Davi] = 0m }));

        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.Itens.Select(i => (i.ProfissionalId, i.Desfecho)).Should().Equal(
            (c.Ana, DesfechoNoLote.Fechado), (c.Bruno, DesfechoNoLote.Recusado), (c.Davi, DesfechoNoLote.Recusado));
        r.Valor!.Itens[1].Frase.Should().Be(desativado);
        r.Valor!.Itens[2].Frase.Should().Be("Não há valor de repasse a fechar neste mês.");
        (await a.Banco().Set<FechamentoDeRepasse>().Select(f => f.ProfissionalId).ToListAsync()).Should().Equal(c.Ana);
        (await a.Banco().Set<Titulo>().CountAsync(t => t.Origem == OrigemDoTitulo.Repasse)).Should().Be(1, "o recusado não deixa conta pela metade");
    }

    [FatoComBanco]
    public async Task Recusa_do_lote_inteiro_nao_grava_nada_e_quem_nao_pode_fechar_e_recusado()
    {
        var c = await OutubroAsync();
        await using var a = c.A;
        var repasses = () => a.Servico<IServicoDeRepasses>();
        var trilhaAntes = await a.Banco().Set<RegistroDeAuditoria>().CountAsync();

        var semVencimento = await repasses().FecharEmLoteAsync(new PedidoDeFechamentoEmLote(2026, 10, null, [c.Ana, c.Bruno]));
        (semVencimento.Campo, semVencimento.Mensagem).Should().Be(("vencimento", "Informe o vencimento da conta a pagar."));
        (await repasses().FecharEmLoteAsync(new PedidoDeFechamentoEmLote(2026, 10, new DateOnly(2026, 11, 11), [c.Ana]))).Mensagem
            .Should().Be("O vencimento da conta a pagar não pode ser antes de hoje.");
        (await repasses().FecharEmLoteAsync(new PedidoDeFechamentoEmLote(2026, 10, Vencimento, []))).Campo.Should().Be("profissionais");
        (await repasses().FecharEmLoteAsync(new PedidoDeFechamentoEmLote(2026, 11, Vencimento, [c.Ana]))).Mensagem.Should().StartWith("Novembro de 2026 ainda não terminou");

        a.Usuario.EntrarComoFinanceiro();
        var semPermissao = await repasses().FecharEmLoteAsync(new PedidoDeFechamentoEmLote(2026, 10, Vencimento, [c.Ana]));
        (semPermissao.Motivo, semPermissao.Mensagem).Should().Be((MotivoDaFalha.SemPermissao, "Só a gestora fecha o repasse e gera a conta a pagar."));
        (await repasses().PreverLoteAsync(2026, 10)).Prontos.Should().HaveCount(3, "ver a prévia pede só Financeiro.Ver");

        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync()).Should().Be(0);
        (await a.Banco().Set<Titulo>().CountAsync(t => t.Origem == OrigemDoTitulo.Repasse)).Should().Be(0);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync()).Should().Be(trilhaAntes, "recusa não deixa trilha de ato que não houve");

        // Sem Financeiro.Ver, nem a prévia: a leitura é recusada (a tela já escondia o lote).
        a.Usuario.Entrar("Pessoa Sem Financeiro", []);
        await FluentActions.Awaiting(() => repasses().PreverLoteAsync(2026, 10)).Should().ThrowAsync<UnauthorizedAccessException>();
        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync()).Should().Be(0);
    }

    [FatoComBanco]
    public async Task Dois_envios_do_mesmo_lote_ao_mesmo_tempo_fecham_cada_repasse_uma_vez_so()
    {
        var c = await OutubroAsync();
        await using var a = c.A;
        var pedido = new PedidoDeFechamentoEmLote(2026, 10, Vencimento, [c.Ana, c.Bruno, c.Caio], Guid.NewGuid(),
            new Dictionary<Guid, decimal> { [c.Ana] = 90m, [c.Bruno] = 75m, [c.Caio] = 60m });

        var servicos = Enumerable.Range(0, 3).Select(_ => a.Servico<IServicoDeRepasses>()).ToList(); // um escopo (uma "tela") por envio
        var respostas = await Task.WhenAll(servicos.Select(s => Task.Run(() => s.FecharEmLoteAsync(pedido))));

        respostas.Should().OnlyContain(r => r.Sucesso);
        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync()).Should().Be(3);
        (await a.Banco().Set<Titulo>().CountAsync(t => t.Origem == OrigemDoTitulo.Repasse)).Should().Be(3);
        respostas.SelectMany(r => r.Valor!.Itens).Where(i => i.Desfecho == DesfechoNoLote.Fechado).Select(i => i.FechamentoId).Distinct().Should().HaveCount(3,
            "cada repasse foi fechado por um só envio; os outros envios só o reconhecem");
        (await a.Banco().Set<Contraparte>().CountAsync(x => x.Nome == Caio.Nome)).Should().Be(1, "três envios juntos não criam três cadastros");
    }

    [FatoComBanco]
    public async Task Valor_que_mudou_depois_da_previa_recusa_aquele_profissional_e_fecha_os_outros()
    {
        var c = await OutubroAsync();
        await using var a = c.A;
        var previa = await a.Servico<IServicoDeRepasses>().PreverLoteAsync(2026, 10);
        var valores = previa.Prontos.ToDictionary(p => p.ProfissionalId, p => p.Valor);
        valores[c.Bruno] = 50m; // a prévia que a pessoa viu (antes de outra guia ser baixada, por exemplo) não bate com o recálculo de agora

        var r = await a.Servico<IServicoDeRepasses>().FecharEmLoteAsync(
            new PedidoDeFechamentoEmLote(2026, 10, Vencimento, [c.Ana, c.Bruno], Guid.NewGuid(), valores));

        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.Itens.Select(i => (i.ProfissionalId, i.Desfecho)).Should().Equal((c.Ana, DesfechoNoLote.Fechado), (c.Bruno, DesfechoNoLote.Recusado));
        r.Valor!.Itens[1].Frase.Should().Be("O valor mudou desde a prévia: abra a prévia de novo.");
        (await a.Banco().Set<FechamentoDeRepasse>().Select(f => f.ProfissionalId).ToListAsync()).Should().Equal(c.Ana);
        (await a.Banco().Set<Titulo>().CountAsync(t => t.Origem == OrigemDoTitulo.Repasse)).Should().Be(1);

        // Sem o valor da prévia (pedido montado sem ela): ninguém fecha.
        var semValores = await a.Servico<IServicoDeRepasses>().FecharEmLoteAsync(new PedidoDeFechamentoEmLote(2026, 10, Vencimento, [c.Bruno], Guid.NewGuid()));
        semValores.Valor!.Itens.Should().ContainSingle().Which.Desfecho.Should().Be(DesfechoNoLote.Recusado);
        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync()).Should().Be(1);
    }
}
