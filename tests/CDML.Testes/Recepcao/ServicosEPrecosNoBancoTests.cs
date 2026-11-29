using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Aplicacao.Cadastros.Servicos;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v93 (dono): Serviços e preços num lugar só. A consulta é a especialidade (preço por Especialidade, sem tipo); exame, sessão e
/// pacote pelo cadastro de sempre; Particular e uma coluna por convênio; vigência e histórico; nenhum profissional exigido.
/// PostgreSQL de verdade, dados fictícios. Hoje é quinta, 19/11/2026.
/// </summary>
public class ServicosEPrecosNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 19);

    private static readonly string[] Gestora =
    [
        .. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular, PermissoesDasEspecialidades.Configurar,
        PermissoesDoFaturamento.Configurar, PermissoesDaRecepcao.Ver,
    ];

    private sealed record Cenario(AmbienteComBanco A, IServicosEPrecos S, Guid Cartao);

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        a.Usuario.Entrar("Renata Gestora", Gestora);
        var categoria = await a.CategoriaAsync("1.01");
        var cartao = await a.Servico<IServicoDeConvenios>().CriarComCadastroAsync("Cartão Fictício Lume", null,
            new DadosDoConvenioDeFaturamento(Guid.Empty, "", categoria, EhOperadoraAns: false));
        cartao.Sucesso.Should().BeTrue(cartao.Mensagem);
        return new Cenario(a, a.Servico<IServicosEPrecos>(), cartao.Valor);
    }

    private static async Task<ServicoNaLista> LinhaAsync(Cenario c, string nome, GrupoDeServicos grupo = GrupoDeServicos.Todos) =>
        (await c.S.ListarAsync(new FiltroDoCatalogo(nome, grupo))).Linhas.Single(l => l.Nome == nome);

    [FatoComBanco]
    public async Task Nova_consulta_cria_a_especialidade_o_tipo_e_os_precos_num_salvamento_e_o_agendar_acha_o_preco()
    {
        var c = await CenarioAsync();
        await using var a = c.A;

        var r = await c.S.CriarAsync(new NovoServico(TipoDeServico.Consulta, "Hebiatria Fictícia", null, 40,
            [new PrecoInicial(null, 213m), new PrecoInicial(c.Cartao, 167m)], RetornoGratisEmDias: 21));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.Tipo.Should().Be(TipoDeServico.Consulta);

        var esp = await a.Banco().Set<EspecialidadeDaClinica>().SingleAsync(e => e.Id == r.Valor!.Id);
        (esp.Nome, esp.Ativa, esp.RetornoGratisEmDias).Should().Be(("Hebiatria Fictícia", true, 21));
        var tipo = await a.Banco().Set<TipoDeAtendimentoDaAgenda>().SingleAsync(t => t.Especialidade == "Hebiatria Fictícia");
        (tipo.Nome, tipo.Natureza, tipo.DuracaoEmMinutos).Should().Be(("Consulta de hebiatria Fictícia", TipoDeAgendamento.Consulta, 40));
        var precos = await a.Banco().Set<PrecoDoParticular>().Where(p => p.Especialidade == "Hebiatria Fictícia").ToListAsync();
        precos.Should().HaveCount(2).And.OnlyContain(p => p.Tipo == TipoDeAgendamento.Consulta && p.TipoDeAtendimentoId == null && p.ProfissionalId == null);

        // A linha na lista: Particular e o cartão; a duração do tipo; o retorno.
        var linha = await LinhaAsync(c, "Hebiatria Fictícia", GrupoDeServicos.Consultas);
        (linha.Celula(null)!.Valor, linha.Celula(c.Cartao)!.Valor, linha.DuracaoEmMinutos, linha.Retorno).Should().Be(((decimal?)213m, (decimal?)167m, (int?)40, (string?)"Retorno grátis em 21 dias"));

        // O Agendar acha o preço pela especialidade do tipo escolhido, com qualquer profissional (nenhum ligado ao preço).
        var todos = await a.Banco().Set<PrecoDoParticular>().ToListAsync();
        TabelaDoParticular.PrecoPara(todos, TipoDeAgendamento.Consulta, null, Guid.NewGuid(), Hoje, "Hebiatria Fictícia", tipo.Id)!.Valor.Should().Be(213m);
        TabelaDoParticular.PrecoPara(todos, TipoDeAgendamento.Consulta, null, Guid.NewGuid(), Hoje, "Hebiatria Fictícia", tipo.Id, c.Cartao)!.Valor.Should().Be(167m);

        // De novo o mesmo nome: recusa no campo, sem segunda linha.
        var repetida = await c.S.CriarAsync(new NovoServico(TipoDeServico.Consulta, "hebiatria fictícia", null, 30, []));
        (repetida.Sucesso, repetida.Campo).Should().Be((false, "nome"));
        repetida.Mensagem.Should().Contain("já está na lista");
    }

    [FatoComBanco]
    public async Task Novo_servico_e_tudo_ou_nada_um_convenio_encerrado_nao_deixa_especialidade_nem_tipo_pela_metade()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var r = await c.S.CriarAsync(new NovoServico(TipoDeServico.Consulta, "Foniatria Fictícia", null, 30,
            [new PrecoInicial(null, 151m), new PrecoInicial(Guid.NewGuid(), 99m)]));
        (r.Sucesso, r.Campo).Should().Be((false, "preco"));
        (await a.Banco().Set<EspecialidadeDaClinica>().AnyAsync(e => e.Nome == "Foniatria Fictícia")).Should().BeFalse();
        (await a.Banco().Set<TipoDeAtendimentoDaAgenda>().AnyAsync(t => t.Especialidade == "Foniatria Fictícia")).Should().BeFalse();
        (await a.Banco().Set<PrecoDoParticular>().AnyAsync(p => p.Valor == 151m)).Should().BeFalse();

        // Só a permissão do cadastro (sem a da tabela): cria sem preço, mas não com preço.
        a.Usuario.Entrar("Paula Cadastro", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDasEspecialidades.Configurar]);
        var semPermissao = await c.S.CriarAsync(new NovoServico(TipoDeServico.Exame, "USG fictícia de punho", null, 20, [new PrecoInicial(null, 77m)]));
        semPermissao.Sucesso.Should().BeFalse();
        (await a.Banco().Set<TipoDeAtendimentoDaAgenda>().AnyAsync(t => t.Nome == "USG fictícia de punho")).Should().BeFalse();
        (await c.S.CriarAsync(new NovoServico(TipoDeServico.Exame, "USG fictícia de punho", null, 20, []))).Sucesso.Should().BeTrue();
    }

    [FatoComBanco]
    public async Task Preco_na_celula_abre_vigencia_nova_corrige_no_mesmo_dia_e_o_historico_guarda_tudo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Relogio.Hoje = Hoje.AddDays(-10);
        var exame = (await c.S.CriarAsync(new NovoServico(TipoDeServico.Exame, "Doppler fictício de tornozelo", null, 30, [new PrecoInicial(null, 181m)])))!.Valor!;

        a.Relogio.Hoje = Hoje;
        (await c.S.DefinirPrecoAsync(new DefinicaoDePreco(exame, null, 181m))).Sucesso.Should().BeTrue();
        (await a.Banco().Set<PrecoDoParticular>().CountAsync(p => p.TipoDeAtendimentoId == exame.Id)).Should().Be(1, "o mesmo preço não abre vigência nova");

        (await c.S.DefinirPrecoAsync(new DefinicaoDePreco(exame, null, 197m))).Sucesso.Should().BeTrue();
        // Erro de digitação no mesmo dia: corrige, sem fechar um preço de um dia só.
        (await c.S.DefinirPrecoAsync(new DefinicaoDePreco(exame, null, 193m))).Sucesso.Should().BeTrue();
        // O cartão ganha preço na célula dele, sem mexer no particular.
        (await c.S.DefinirPrecoAsync(new DefinicaoDePreco(exame, c.Cartao, 143m))).Sucesso.Should().BeTrue();

        var linha = await LinhaAsync(c, "Doppler fictício de tornozelo", GrupoDeServicos.Exames);
        (linha.Celula(null)!.Valor, linha.Celula(null)!.Desde, linha.Celula(c.Cartao)!.Valor).Should().Be(((decimal?)193m, (DateOnly?)Hoje, (decimal?)143m));

        var aberto = (await c.S.AbrirAsync(exame))!;
        aberto.Historico.Where(h => h.ConvenioId == null).OrderBy(h => h.CriadoEm).Select(h => (h.Valor, h.De, h.Ate)).Should().Equal(
            (181m, Hoje.AddDays(-10), (DateOnly?)Hoje.AddDays(-1)), (197m, Hoje, (DateOnly?)Hoje.AddDays(-1)), (193m, Hoje, (DateOnly?)null));
        aberto.Historico.Single(h => h.Valor == 197m).Corrigido.Should().BeTrue();

        var todos = await a.Banco().Set<PrecoDoParticular>().ToListAsync();
        TabelaDoParticular.PrecoPara(todos, TipoDeAgendamento.Exame, null, Guid.NewGuid(), Hoje.AddDays(-1), null, exame.Id)!.Valor.Should().Be(181m, "ontem valia o antigo");
        TabelaDoParticular.PrecoPara(todos, TipoDeAgendamento.Exame, null, Guid.NewGuid(), Hoje, null, exame.Id)!.Valor.Should().Be(193m);

        // Tirar o preço do cartão: a célula volta a "—" e o preço do particular segue.
        (await c.S.DefinirPrecoAsync(new DefinicaoDePreco(exame, c.Cartao, null))).Sucesso.Should().BeTrue();
        linha = await LinhaAsync(c, "Doppler fictício de tornozelo");
        (linha.Celula(null)!.Valor, linha.Celula(c.Cartao)!.Valor).Should().Be(((decimal?)193m, (decimal?)null));

        // Valor inválido: recusa no campo, nada gravado.
        var r = await c.S.DefinirPrecoAsync(new DefinicaoDePreco(exame, null, -1m));
        (r.Sucesso, r.Campo).Should().Be((false, "preco"));
    }

    [FatoComBanco]
    public async Task Preco_so_de_um_profissional_e_excecao_dentro_do_servico()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Serviço", "CRM", "654401", "SP", "225125", null)))!.Valor!;
        var sessao = (await c.S.CriarAsync(new NovoServico(TipoDeServico.Sessao, "Sessão fictícia de laser", "", 50, [new PrecoInicial(null, 229m)])))!.Valor!;
        (await c.S.DefinirPrecoAsync(new DefinicaoDePreco(sessao, null, 259m, ProfissionalId: prof))).Sucesso.Should().BeTrue();

        var linha = await LinhaAsync(c, "Sessão fictícia de laser", GrupoDeServicos.Sessoes);
        (linha.Celula(null)!.Valor, linha.Celula(null)!.Excecoes).Should().Be(((decimal?)229m, 1));
        var aberto = (await c.S.AbrirAsync(sessao))!;
        aberto.Excecoes.Should().ContainSingle(x => x.ProfissionalId == prof && x.Valor == 259m);

        var todos = await a.Banco().Set<PrecoDoParticular>().ToListAsync();
        TabelaDoParticular.PrecoPara(todos, TipoDeAgendamento.Sessao, null, prof, Hoje, null, sessao.Id)!.Valor.Should().Be(259m);
        TabelaDoParticular.PrecoPara(todos, TipoDeAgendamento.Sessao, null, Guid.NewGuid(), Hoje, null, sessao.Id)!.Valor.Should().Be(229m);
    }

    [FatoComBanco]
    public async Task Pacote_novo_e_troca_de_preco_saem_do_catalogo_e_entram_de_novo_sem_mudar_quem_comprou()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var conv = await c.S.CriarAsync(new NovoServico(TipoDeServico.Pacote, "Pacote fictício de pilates", null, 50, [new PrecoInicial(c.Cartao, 100m)], Sessoes: 8));
        (conv.Sucesso, conv.Campo).Should().Be((false, "preco"), "pacote é do particular");

        var r = await c.S.CriarAsync(new NovoServico(TipoDeServico.Pacote, "Pacote fictício de pilates", null, 50, [new PrecoInicial(null, 733m)], Sessoes: 8));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var pacote = await a.Banco().Set<PacoteDoCatalogo>().SingleAsync(p => p.Id == r.Valor!.Id);
        (pacote.Sessoes, pacote.Preco, pacote.ValidadeEmDias, pacote.Tipo).Should().Be((8, 733m, 90, TipoDeAgendamento.Sessao));
        var sessao = await a.Banco().Set<TipoDeAtendimentoDaAgenda>().SingleAsync(t => t.Id == pacote.TipoDeAtendimentoId);
        (sessao.Nome, sessao.Natureza, sessao.DuracaoEmMinutos).Should().Be(("Pacote fictício de pilates", TipoDeAgendamento.Sessao, 50));

        (await c.S.DefinirPrecoAsync(new DefinicaoDePreco(r.Valor!, null, 761m))).Sucesso.Should().BeTrue();
        var catalogo = await a.Banco().Set<PacoteDoCatalogo>().Where(p => p.Nome == "Pacote fictício de pilates").ToListAsync();
        catalogo.Should().HaveCount(2);
        catalogo.Single(p => p.Id == r.Valor!.Id).Ativo.Should().BeFalse();
        catalogo.Single(p => p.Ativo).Preco.Should().Be(761m);
        var linha = await LinhaAsync(c, "Pacote fictício de pilates", GrupoDeServicos.Pacotes);
        (linha.Celula(null)!.Valor, linha.Celula(c.Cartao)!.Editavel, linha.Sessoes).Should().Be(((decimal?)761m, false, (int?)8));
    }

    [FatoComBanco]
    public async Task Busca_pilulas_e_retorno_da_consulta()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        (await c.S.CriarAsync(new NovoServico(TipoDeServico.Consulta, "Cardiologia Fictícia", null, 30, [new PrecoInicial(null, 311m)]))).Sucesso.Should().BeTrue();
        (await c.S.CriarAsync(new NovoServico(TipoDeServico.Exame, "USG fictícia de ombro", null, 20, [new PrecoInicial(null, 117m)]))).Sucesso.Should().BeTrue();
        (await c.S.CriarAsync(new NovoServico(TipoDeServico.Sessao, "Botox fictício", null, 30, [new PrecoInicial(null, 1009m)]))).Sucesso.Should().BeTrue();

        (await c.S.ListarAsync(new FiltroDoCatalogo("consulta de cardiologia"))).Linhas.Select(l => l.Nome).Should().Equal("Cardiologia Fictícia");
        (await c.S.ListarAsync(new FiltroDoCatalogo("usg"))).Linhas.Select(l => l.Nome).Should().Equal("USG fictícia de ombro");
        var todos = await c.S.ListarAsync(new FiltroDoCatalogo("fictíci"));
        (todos.Contagens[GrupoDeServicos.Consultas], todos.Contagens[GrupoDeServicos.Exames], todos.Contagens[GrupoDeServicos.Sessoes]).Should().Be((1, 1, 1));
        (await c.S.ListarAsync(new FiltroDoCatalogo("fictíci", GrupoDeServicos.Sessoes))).Linhas.Select(l => l.Nome).Should().Equal("Botox fictício");
        todos.Colunas.Select(x => x.Nome).Should().StartWith("Particular").And.Contain("Cartão Fictício Lume");

        // O retorno: 0 = cobrado, com preço próprio; a especialidade guarda o prazo.
        var cardio = (await LinhaAsync(c, "Cardiologia Fictícia")).Chave;
        (await c.S.AlterarAsync(cardio, new DadosDoServico(RetornoGratisEmDias: 0))).Sucesso.Should().BeTrue();
        (await c.S.DefinirPrecoAsync(new DefinicaoDePreco(cardio, null, 0m, Retorno: true))).Sucesso.Should().BeTrue();
        var aberta = (await c.S.AbrirAsync(cardio))!;
        (aberta.RetornoGratisEmDias, aberta.PrecosDoRetorno![0].Valor).Should().Be(((int?)0, (decimal?)0m));
        (await LinhaAsync(c, "Cardiologia Fictícia")).Retorno.Should().Be("Retorno cobrado");
        var invalido = await c.S.AlterarAsync(cardio, new DadosDoServico(RetornoGratisEmDias: 400));
        (invalido.Sucesso, invalido.Campo).Should().Be((false, "retornoGratisEmDias"));
    }

    [FatoComBanco]
    public async Task Renomear_a_especialidade_leva_o_preco_da_consulta_junto()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var chave = (await c.S.CriarAsync(new NovoServico(TipoDeServico.Consulta, "Angiologia Fictícia", null, 30, [new PrecoInicial(null, 347m), new PrecoInicial(c.Cartao, 293m)])))!.Valor!;
        (await c.S.AlterarAsync(chave, new DadosDoServico(Nome: "Angiologia e Vascular Fictícia"))).Sucesso.Should().BeTrue();

        var linha = await LinhaAsync(c, "Angiologia e Vascular Fictícia");
        (linha.Celula(null)!.Valor, linha.Celula(c.Cartao)!.Valor).Should().Be(((decimal?)347m, (decimal?)293m), "o preço é guardado pelo nome e vai junto na renomeação");
        (await a.Banco().Set<PrecoDoParticular>().CountAsync(p => p.Especialidade == "Angiologia Fictícia")).Should().Be(0);
    }

    [FatoComBanco]
    public async Task Desativar_e_reativar_pelo_cadastro_de_sempre()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var exame = (await c.S.CriarAsync(new NovoServico(TipoDeServico.Exame, "Raio-x fictício de mão", null, 15, [])))!.Valor!;
        (await c.S.DesativarAsync(exame)).Sucesso.Should().BeTrue();
        (await c.S.ListarAsync(new FiltroDoCatalogo("raio-x"))).Linhas.Should().BeEmpty();
        (await c.S.ListarAsync(new FiltroDoCatalogo("raio-x", Inativos: true))).Linhas.Should().ContainSingle(l => !l.Ativo);
        (await c.S.ReativarAsync(exame)).Sucesso.Should().BeTrue();
        (await LinhaAsync(c, "Raio-x fictício de mão")).Ativo.Should().BeTrue();
    }

    [FatoComBanco]
    public async Task O_preco_geral_antigo_aparece_numa_linha_propria_e_troca_pela_celula()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        // O preço da tabela antiga sem especialidade nem atendimento ("Consulta · todo o tipo"): a recepção cobra por ele.
        (await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta", 163m, Hoje.AddDays(-30)))).Sucesso.Should().BeTrue();
        var lista = await c.S.ListarAsync(new FiltroDoCatalogo(null, GrupoDeServicos.Consultas));
        var geral = lista.Linhas.Single(l => l.Chave.Tipo == TipoDeServico.Geral);
        (geral.Nome, geral.Celula(null)!.Valor).Should().Be(("Consulta (qualquer especialidade)", (decimal?)163m));
        geral.Chave.TipoDoGeral.Should().Be(TipoDeAgendamento.Consulta);

        (await c.S.DefinirPrecoAsync(new DefinicaoDePreco(geral.Chave, null, 171m))).Sucesso.Should().BeTrue();
        var todos = await a.Banco().Set<PrecoDoParticular>().ToListAsync();
        TabelaDoParticular.PrecoPara(todos, TipoDeAgendamento.Consulta, null, Guid.NewGuid(), Hoje, "Qualquer Fictícia")!.Valor.Should().Be(171m);
        (await c.S.DesativarAsync(geral.Chave)).Sucesso.Should().BeFalse("a linha geral não se desativa: tira-se o preço");
    }
}
