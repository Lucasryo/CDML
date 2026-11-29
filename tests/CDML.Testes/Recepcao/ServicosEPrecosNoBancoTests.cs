using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Aplicacao.Cadastros.Servicos;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v93 (dono): Serviços e preços num lugar só; v95 (dono: "sem especialidades", "retira o retorno grátis"): toda linha é um tipo de
/// atendimento de nome livre, com o preço pelo tipo; Particular e uma coluna por convênio; vigência e histórico; o preço de um
/// profissional é só a exceção dentro do tipo. PostgreSQL de verdade, dados fictícios. Hoje é quinta, 19/11/2026.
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

    private static Task<PrecoDoParticular?> PrecoAsync(AmbienteComBanco a, TipoDeAgendamento tipo, Guid? atendimento, Guid profissional, Guid? convenio = null) =>
        a.Banco().Set<PrecoDoParticular>().ToListAsync().ContinueWith(t =>
            ContaDoAgendamento.PrecoPeloCatalogoAsync(a.Servico<CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro>(), t.Result, tipo, null, profissional, Hoje, atendimento, convenio)).Unwrap();

    [FatoComBanco]
    public async Task Nova_consulta_tem_nome_livre_sem_especialidade_e_o_agendar_acha_o_preco_pelo_tipo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;

        var r = await c.S.CriarAsync(new NovoServico(TipoDeServico.Consulta, "Consulta cardiológica fictícia", 40,
            [new PrecoInicial(null, 213m), new PrecoInicial(c.Cartao, 167m)]));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.Tipo.Should().Be(TipoDeServico.Consulta);

        var tipo = await a.Banco().Set<TipoDeAtendimentoDaAgenda>().SingleAsync(t => t.Id == r.Valor!.Id);
        (tipo.Nome, tipo.Natureza, tipo.DuracaoEmMinutos, tipo.Especialidade).Should().Be(("Consulta cardiológica fictícia", TipoDeAgendamento.Consulta, 40, (string?)null));
        (await a.Banco().Set<EspecialidadeDaClinica>().CountAsync()).Should().Be(0, "v95: o Novo serviço não cria especialidade");
        var precos = await a.Banco().Set<PrecoDoParticular>().Where(p => p.TipoDeAtendimentoId == tipo.Id).ToListAsync();
        precos.Should().HaveCount(2).And.OnlyContain(p => p.Tipo == TipoDeAgendamento.Consulta && p.Especialidade == null && p.ProfissionalId == null);

        var linha = await LinhaAsync(c, "Consulta cardiológica fictícia", GrupoDeServicos.Consultas);
        (linha.Celula(null)!.Valor, linha.Celula(c.Cartao)!.Valor, linha.DuracaoEmMinutos).Should().Be(((decimal?)213m, (decimal?)167m, (int?)40));

        // O Agendar: o preço do TIPO, com qualquer profissional (nenhum ligado ao preço), particular ou na tabela do cartão.
        (await PrecoAsync(a, TipoDeAgendamento.Consulta, tipo.Id, Guid.NewGuid()))!.Valor.Should().Be(213m);
        (await PrecoAsync(a, TipoDeAgendamento.Consulta, tipo.Id, Guid.NewGuid(), c.Cartao))!.Valor.Should().Be(167m);
        (await PrecoAsync(a, TipoDeAgendamento.Consulta, Guid.NewGuid(), Guid.NewGuid())).Should().BeNull("outro tipo não pega este preço");

        // De novo o mesmo nome: recusa no campo, sem segunda linha.
        var repetida = await c.S.CriarAsync(new NovoServico(TipoDeServico.Consulta, "consulta cardiológica fictícia", 30, []));
        (repetida.Sucesso, repetida.Campo).Should().Be((false, "nome"));
    }

    [FatoComBanco]
    public async Task Retorno_e_um_tipo_comum_com_o_proprio_preco_que_pode_ser_zero()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var r = await c.S.CriarAsync(new NovoServico(TipoDeServico.Retorno, "Retorno fictício", 20, [new PrecoInicial(null, 0m), new PrecoInicial(c.Cartao, 35m)]));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.Tipo.Should().Be(TipoDeServico.Retorno);
        (await a.Banco().Set<TipoDeAtendimentoDaAgenda>().SingleAsync(t => t.Id == r.Valor!.Id)).Natureza.Should().Be(TipoDeAgendamento.Retorno);

        (await PrecoAsync(a, TipoDeAgendamento.Retorno, r.Valor!.Id, Guid.NewGuid()))!.Valor.Should().Be(0m, "o retorno cobra o preço dele, zero se a clínica quiser");
        (await PrecoAsync(a, TipoDeAgendamento.Retorno, r.Valor!.Id, Guid.NewGuid(), c.Cartao))!.Valor.Should().Be(35m);
        (await PrecoAsync(a, TipoDeAgendamento.Consulta, r.Valor!.Id, Guid.NewGuid())).Should().BeNull("o preço do retorno não vale para consulta");

        var achados = await c.S.ListarAsync(new FiltroDoCatalogo("retorno"));
        achados.Linhas.Should().ContainSingle(l => l.Nome == "Retorno fictício").Which.Grupo.Should().Be(GrupoDeServicos.Consultas);
        var aberto = (await c.S.AbrirAsync(r.Valor!))!;
        (aberto.Nome, aberto.DuracaoEmMinutos).Should().Be(("Retorno fictício", (int?)20));
        ChaveDoServico.Ler("tipodeconsulta:" + r.Valor!.Id)!.Tipo.Should().Be(TipoDeServico.Consulta, "o link antigo da v93 é lido como consulta");
    }

    [FatoComBanco]
    public async Task Novo_servico_e_tudo_ou_nada_um_convenio_encerrado_nao_deixa_tipo_pela_metade()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var r = await c.S.CriarAsync(new NovoServico(TipoDeServico.Consulta, "Consulta fictícia de foniatria", 30,
            [new PrecoInicial(null, 151m), new PrecoInicial(Guid.NewGuid(), 99m)]));
        (r.Sucesso, r.Campo).Should().Be((false, "preco"));
        (await a.Banco().Set<TipoDeAtendimentoDaAgenda>().AnyAsync(t => t.Nome == "Consulta fictícia de foniatria")).Should().BeFalse();
        (await a.Banco().Set<PrecoDoParticular>().AnyAsync(p => p.Valor == 151m)).Should().BeFalse();

        // Só a permissão do cadastro (sem a da tabela): cria sem preço, mas não com preço.
        a.Usuario.Entrar("Paula Cadastro", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDasEspecialidades.Configurar]);
        var semPermissao = await c.S.CriarAsync(new NovoServico(TipoDeServico.Exame, "USG fictícia de punho", 20, [new PrecoInicial(null, 77m)]));
        semPermissao.Sucesso.Should().BeFalse();
        (await a.Banco().Set<TipoDeAtendimentoDaAgenda>().AnyAsync(t => t.Nome == "USG fictícia de punho")).Should().BeFalse();
        (await c.S.CriarAsync(new NovoServico(TipoDeServico.Exame, "USG fictícia de punho", 20, []))).Sucesso.Should().BeTrue();
    }

    [FatoComBanco]
    public async Task Preco_na_celula_abre_vigencia_nova_corrige_no_mesmo_dia_e_o_historico_guarda_tudo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Relogio.Hoje = Hoje.AddDays(-10);
        var exame = (await c.S.CriarAsync(new NovoServico(TipoDeServico.Exame, "Doppler fictício de tornozelo", 30, [new PrecoInicial(null, 181m)])))!.Valor!;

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
        var sessao = (await c.S.CriarAsync(new NovoServico(TipoDeServico.Sessao, "Sessão fictícia de laser", 50, [new PrecoInicial(null, 229m)])))!.Valor!;
        (await c.S.DefinirPrecoAsync(new DefinicaoDePreco(sessao, null, 259m, ProfissionalId: prof))).Sucesso.Should().BeTrue();

        var linha = await LinhaAsync(c, "Sessão fictícia de laser", GrupoDeServicos.Sessoes);
        (linha.Celula(null)!.Valor, linha.Celula(null)!.Excecoes).Should().Be(((decimal?)229m, 1));
        var aberto = (await c.S.AbrirAsync(sessao))!;
        aberto.Excecoes.Should().ContainSingle(x => x.ProfissionalId == prof && x.Valor == 259m);

        (await PrecoAsync(a, TipoDeAgendamento.Sessao, sessao.Id, prof))!.Valor.Should().Be(259m, "a exceção muda só o preço dele");
        (await PrecoAsync(a, TipoDeAgendamento.Sessao, sessao.Id, Guid.NewGuid()))!.Valor.Should().Be(229m);
    }

    [FatoComBanco]
    public async Task Pacote_novo_e_troca_de_preco_saem_do_catalogo_e_entram_de_novo_sem_mudar_quem_comprou()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var conv = await c.S.CriarAsync(new NovoServico(TipoDeServico.Pacote, "Pacote fictício de pilates", 50, [new PrecoInicial(c.Cartao, 100m)], Sessoes: 8));
        (conv.Sucesso, conv.Campo).Should().Be((false, "preco"), "pacote é do particular");

        var r = await c.S.CriarAsync(new NovoServico(TipoDeServico.Pacote, "Pacote fictício de pilates", 50, [new PrecoInicial(null, 733m)], Sessoes: 8));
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
    public async Task Busca_acha_em_todos_os_tipos_e_as_pilulas_contam()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        (await c.S.CriarAsync(new NovoServico(TipoDeServico.Consulta, "Consulta fictícia de cardiologia", 30, [new PrecoInicial(null, 311m)]))).Sucesso.Should().BeTrue();
        (await c.S.CriarAsync(new NovoServico(TipoDeServico.Exame, "USG fictícia de ombro", 20, [new PrecoInicial(null, 117m)]))).Sucesso.Should().BeTrue();
        (await c.S.CriarAsync(new NovoServico(TipoDeServico.Sessao, "Colocação fictícia de DIU", 30, [new PrecoInicial(null, 1009m)]))).Sucesso.Should().BeTrue();

        (await c.S.ListarAsync(new FiltroDoCatalogo("cardiologista"))).Linhas.Select(l => l.Nome).Should().Equal("Consulta fictícia de cardiologia");
        (await c.S.ListarAsync(new FiltroDoCatalogo("usg"))).Linhas.Select(l => l.Nome).Should().Equal("USG fictícia de ombro");
        (await c.S.ListarAsync(new FiltroDoCatalogo("diu"))).Linhas.Select(l => l.Nome).Should().Equal("Colocação fictícia de DIU");
        var todos = await c.S.ListarAsync(new FiltroDoCatalogo("fictíci"));
        (todos.Contagens[GrupoDeServicos.Consultas], todos.Contagens[GrupoDeServicos.Exames], todos.Contagens[GrupoDeServicos.Sessoes]).Should().Be((1, 1, 1));
        (await c.S.ListarAsync(new FiltroDoCatalogo("fictíci", GrupoDeServicos.Sessoes))).Linhas.Select(l => l.Nome).Should().Equal("Colocação fictícia de DIU");
        todos.Colunas.Select(x => x.Nome).Should().StartWith("Particular").And.Contain("Cartão Fictício Lume");
    }

    [FatoComBanco]
    public async Task Renomear_o_tipo_leva_o_preco_junto()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var chave = (await c.S.CriarAsync(new NovoServico(TipoDeServico.Consulta, "Consulta fictícia de angiologia", 30, [new PrecoInicial(null, 347m), new PrecoInicial(c.Cartao, 293m)])))!.Valor!;
        (await c.S.AlterarAsync(chave, new DadosDoServico(Nome: "Consulta fictícia vascular"))).Sucesso.Should().BeTrue();
        var linha = await LinhaAsync(c, "Consulta fictícia vascular");
        (linha.Celula(null)!.Valor, linha.Celula(c.Cartao)!.Valor).Should().Be(((decimal?)347m, (decimal?)293m), "o preço é do tipo, não do nome");
    }

    [FatoComBanco]
    public async Task Desativar_e_reativar_pelo_cadastro_de_sempre()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var exame = (await c.S.CriarAsync(new NovoServico(TipoDeServico.Exame, "Raio-x fictício de mão", 15, [])))!.Valor!;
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
        (geral.Nome, geral.Celula(null)!.Valor).Should().Be(("Consulta (qualquer)", (decimal?)163m));
        geral.Chave.TipoDoGeral.Should().Be(TipoDeAgendamento.Consulta);

        (await c.S.DefinirPrecoAsync(new DefinicaoDePreco(geral.Chave, null, 171m))).Sucesso.Should().BeTrue();
        var todos = await a.Banco().Set<PrecoDoParticular>().ToListAsync();
        TabelaDoParticular.PrecoPara(todos, TipoDeAgendamento.Consulta, null, Guid.NewGuid(), Hoje)!.Valor.Should().Be(171m);
        (await c.S.DesativarAsync(geral.Chave)).Sucesso.Should().BeFalse("a linha geral não se desativa: tira-se o preço");
    }

    private static readonly Autor Teste = new(null, "Teste fictício");

    /// <summary>O cadastro de antes da v95: a especialidade, o preço por ela (particular, cartão, de um profissional, retorno) e um tipo antigo ligado pelo TEXTO.</summary>
    private static async Task<(Guid Prof, Guid TipoAntigo)> LegadoAsync(Cenario c)
    {
        var a = c.A;
        var agora = a.Relogio.Agora;
        var de = Hoje.AddDays(-60);
        var b = a.Banco();
        b.Add(EspecialidadeDaClinica.Criar("Pneumologia Fictícia", null, 1, Teste, agora));
        b.Add(EspecialidadeDaClinica.Criar("Nefrologia Fictícia", null, 2, Teste, agora));
        var prof = ProfissionalDaClinica.Criar("Dra. Exemplo Legado", "CRM", "654402", "SP", "225125", "Pneumologia Fictícia", null, agora);
        b.Add(prof);
        // A Nefrologia já tinha um tipo de consulta (ligado só pelo texto) e preço só pela especialidade.
        var antigo = TipoDeAtendimentoDaAgenda.Criar("Consulta nefro fictícia", TipoDeAgendamento.Consulta, 45, "nefrologia fictícia", null, null, Teste, agora);
        b.Add(antigo);
        b.Add(PrecoDoParticular.Criar(TipoDeAgendamento.Consulta, null, null, "Consulta de pneumologia", 271m, de, Teste, agora, "Pneumologia Fictícia"));
        b.Add(PrecoDoParticular.Criar(TipoDeAgendamento.Consulta, null, null, "Consulta de pneumologia (cartão)", 199m, de, Teste, agora, "Pneumologia Fictícia", null, c.Cartao));
        b.Add(PrecoDoParticular.Criar(TipoDeAgendamento.Consulta, null, prof.Id, "Consulta de pneumologia (Dra.)", 331m, de, Teste, agora, "Pneumologia Fictícia"));
        b.Add(PrecoDoParticular.Criar(TipoDeAgendamento.Retorno, null, null, "Retorno de pneumologia", 91m, de, Teste, agora, "Pneumologia Fictícia"));
        b.Add(PrecoDoParticular.Criar(TipoDeAgendamento.Consulta, null, null, "Consulta de nefrologia", 263m, de, Teste, agora, "Nefrologia Fictícia"));
        await b.SaveChangesAsync();
        return (prof.Id, antigo.Id);
    }

    [FatoComBanco]
    public async Task A_conversao_da_partida_da_um_tipo_a_cada_preco_por_especialidade_uma_vez_e_o_preco_antigo_sozinho_nao_vale_mais()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (prof, nefro) = await LegadoAsync(c);
        var dados = a.Servico<CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro>();

        // Prova negativa: antes da conversão, sem tipo para a Pneumologia, o preço antigo por especialidade não serve a nada.
        (await PrecoAsync(a, TipoDeAgendamento.Consulta, null, prof)).Should().BeNull("v95: nenhuma regra lê especialidade");

        (await ServicosSemEspecialidade.RodarAsync(dados, a.Relogio.Agora)).Should().Be(2, "Consulta de pneumologia e Retorno de pneumologia");
        var tipos = await a.Banco().Set<TipoDeAtendimentoDaAgenda>().ToListAsync();
        var pneumo = tipos.Single(t => t.Nome == "Consulta de pneumologia Fictícia");
        var retornoPneumo = tipos.Single(t => t.Nome == "Retorno de pneumologia Fictícia");
        (pneumo.Natureza, retornoPneumo.Natureza).Should().Be((TipoDeAgendamento.Consulta, TipoDeAgendamento.Retorno));
        tipos.Should().NotContain(t => t.Nome == "Retorno", "já há um tipo de retorno: o \"Retorno\" de todos só entra quando não há nenhum");
        tipos.Count(t => t.Natureza == TipoDeAgendamento.Consulta).Should().Be(2, "a Nefrologia já tinha o tipo dela (achado pelo texto, sem chave)");

        // O Agendar acha o mesmo valor de antes, pelo tipo; a exceção da Dra. veio junto; o tipo antigo da Nefrologia ganhou o preço.
        (await PrecoAsync(a, TipoDeAgendamento.Consulta, pneumo.Id, Guid.NewGuid()))!.Valor.Should().Be(271m);
        (await PrecoAsync(a, TipoDeAgendamento.Consulta, pneumo.Id, Guid.NewGuid(), c.Cartao))!.Valor.Should().Be(199m);
        (await PrecoAsync(a, TipoDeAgendamento.Consulta, pneumo.Id, prof))!.Valor.Should().Be(331m);
        (await PrecoAsync(a, TipoDeAgendamento.Retorno, retornoPneumo.Id, Guid.NewGuid()))!.Valor.Should().Be(91m);
        (await PrecoAsync(a, TipoDeAgendamento.Consulta, nefro, Guid.NewGuid()))!.Valor.Should().Be(263m);
        (await a.Banco().Set<PrecoDoParticular>().CountAsync(p => p.TipoDeAtendimentoId != null && p.Especialidade != null)).Should().Be(0, "a cópia não leva a especialidade");

        // Uma vez só: rodar de novo não cria nem copia nada (nem depois de a clínica tirar um preço).
        var precos = await a.Banco().Set<PrecoDoParticular>().CountAsync();
        (await ServicosSemEspecialidade.RodarAsync(dados, a.Relogio.Agora)).Should().Be(0);
        (await a.Banco().Set<PrecoDoParticular>().CountAsync()).Should().Be(precos);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == ServicosSemEspecialidade.Acao)).Should().Be(1);

        // Na tela: o tipo aparece com o preço, sem especialidade.
        var linha = await LinhaAsync(c, "Consulta de pneumologia Fictícia", GrupoDeServicos.Consultas);
        (linha.Celula(null)!.Valor, linha.Celula(null)!.Excecoes).Should().Be(((decimal?)271m, 1));
    }

    [FatoComBanco]
    public async Task A_limpeza_tira_todo_vinculo_de_especialidade_com_previa_trilha_e_uma_vez_so()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (prof, nefro) = await LegadoAsync(c);
        var dados = a.Servico<CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro>();

        var previa = await LimpezaDasEspecialidades.PreverAsync(dados);
        (previa.Tipos, previa.Profissionais, previa.Especialidades, previa.PrecosAntigos, previa.ConversaoPendente).Should().Be((1, 1, 2, 5, true));
        previa.Frase(previa: true).Should().StartWith("Vai desligar");
        (await a.Banco().Set<EspecialidadeDaClinica>().CountAsync(e => e.Ativa)).Should().Be(2, "a prévia não grava nada");

        var feito = await LimpezaDasEspecialidades.AplicarAsync(dados, a.Relogio.Agora);
        feito.NadaAFazer.Should().BeFalse();
        (await a.Banco().Set<TipoDeAtendimentoDaAgenda>().CountAsync(t => t.Especialidade != null)).Should().Be(0);
        (await a.Banco().Set<ProfissionalDaClinica>().CountAsync(p => p.Especialidade != null)).Should().Be(0);
        (await a.Banco().Set<PrecoDoParticular>().CountAsync(p => p.Especialidade != null && p.TipoDeAtendimentoId != null)).Should().Be(0);
        (await a.Banco().Set<EspecialidadeDaClinica>().CountAsync(e => e.Ativa)).Should().Be(0);
        (await a.Banco().Set<EspecialidadeDaClinica>().CountAsync()).Should().Be(2, "nada se apaga");
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "especialidades.limpeza")).Should().Be(1);

        // Os preços continuam valendo pelo tipo, depois da limpeza.
        (await PrecoAsync(a, TipoDeAgendamento.Consulta, nefro, Guid.NewGuid()))!.Valor.Should().Be(263m);
        var pneumo = await a.Banco().Set<TipoDeAtendimentoDaAgenda>().SingleAsync(t => t.Nome == "Consulta de pneumologia Fictícia");
        (await PrecoAsync(a, TipoDeAgendamento.Consulta, pneumo.Id, prof))!.Valor.Should().Be(331m);

        // Idempotente: a segunda vez acha zero e não grava trilha nova.
        var de_novo = await LimpezaDasEspecialidades.PreverAsync(dados);
        de_novo.NadaAFazer.Should().BeTrue(de_novo.Frase(previa: true));
        (await LimpezaDasEspecialidades.AplicarAsync(dados, a.Relogio.Agora)).NadaAFazer.Should().BeTrue();
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "especialidades.limpeza")).Should().Be(1);
    }
}
