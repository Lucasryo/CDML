using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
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
/// v93 (dono, "Serviços e preços"): o retorno é a regra da consulta da especialidade, "grátis em até X dias" (padrão 30; 0 = cobrado),
/// e o Agendar, a conta prevista e o balcão leem o MESMO catálogo: a especialidade do serviço escolhido ("Consulta de Cardiologia"), não
/// só a do profissional. PostgreSQL de verdade, dados fictícios. Hoje é quinta, 12/11/2026.
/// </summary>
public class RetornoGratisNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly Autor Gestora = new(null, "Renata Gestora");

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid Paciente, Guid OutroPaciente, Guid ConsultaCardio, Guid ConsultaDermato);

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        await a.ContaAsync("Gaveta da recepção", TipoDeContaFinanceira.CaixaFisico, 100m);
        var banco = await a.ContaAsync("Banco · conta movimento");
        var cardio = EspecialidadeDaClinica.Criar("Cardiologia", null, 1, Gestora, DateTimeOffset.UnixEpoch);
        var dermato = EspecialidadeDaClinica.Criar("Dermatologia", null, 2, Gestora, DateTimeOffset.UnixEpoch);
        dermato.DefinirRetorno(0, Gestora, DateTimeOffset.UnixEpoch); // 0: o retorno da Dermatologia é sempre cobrado
        var consultaCardio = TipoDeAtendimentoDaAgenda.Criar("Consulta de Cardiologia", TipoDeAgendamento.Consulta, 30, "Cardiologia", null, null, Gestora, DateTimeOffset.UnixEpoch);
        var consultaDermato = TipoDeAtendimentoDaAgenda.Criar("Consulta de Dermatologia", TipoDeAgendamento.Consulta, 30, "Dermatologia", null, null, Gestora, DateTimeOffset.UnixEpoch);
        var db = a.Banco();
        db.AddRange(EspecialidadeDaClinica.Criar("Clínica geral", null, 0, Gestora, DateTimeOffset.UnixEpoch), cardio, dermato, consultaCardio, consultaDermato);
        await db.SaveChangesAsync();
        // O profissional é da Clínica geral; a consulta de Cardiologia é um serviço do catálogo (o tipo "Consulta de Cardiologia").
        var criado = await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(
            new DadosDoProfissional("Dra. Exemplo do Retorno", "CRM", "654311", "SP", "225125", "Clínica geral"));
        criado.Sucesso.Should().BeTrue(criado.Mensagem);
        var prof = criado.Valor;

        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        var desde = new DateOnly(2026, 1, 1);
        // Como a tela Serviços e preços grava (CONTRATOS-v93 §1): por especialidade, sem tipo de atendimento.
        foreach (var (tipo, valor, especialidade) in new (TipoDeAgendamento, decimal, string?)[]
                 {
                     (TipoDeAgendamento.Consulta, 280m, null), (TipoDeAgendamento.Consulta, 300m, "Cardiologia"), (TipoDeAgendamento.Retorno, 150m, "Cardiologia"),
                     (TipoDeAgendamento.Consulta, 260m, "Dermatologia"), (TipoDeAgendamento.Retorno, 120m, "Dermatologia"),
                 })
        {
            var r = await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(tipo, null, null, $"{Agendamento.Rotulo(tipo)} {especialidade}".Trim(), valor, desde, especialidade));
            r.Sucesso.Should().BeTrue(r.Mensagem);
        }

        (await tabela.DefinirContasAsync(banco, banco, await a.CategoriaAsync("1.01"))).Sucesso.Should().BeTrue();
        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        var pacientes = a.Servico<IServicoDePacientes>();
        var paciente = (await pacientes.CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Retorno", null, new DateOnly(1981, 4, 2),
            RecepcaoNoBancoTests.Cpf("518237462"), SexoDoPaciente.Feminino, "(11) 90000-0012", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        var outro = (await pacientes.CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Sem Consulta", null, new DateOnly(1979, 7, 9),
            RecepcaoNoBancoTests.Cpf("518237463"), SexoDoPaciente.Masculino, "(11) 90000-0013", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        return new Cenario(a, prof, paciente, outro, consultaCardio.Id, consultaDermato.Id);
    }

    private static async Task<Guid> MarcarAsync(Cenario c, Guid paciente, DateOnly dia, int hora, TipoDeAgendamento tipo, Guid tipoDeAtendimento)
    {
        var r = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, c.Profissional, dia, new TimeOnly(hora, 0), tipo, null,
            TipoDeAtendimentoId: tipoDeAtendimento));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor!.AgendamentoId;
    }

    private static async Task<decimal?> PrevistaAsync(AmbienteComBanco a, Guid agendamento)
    {
        var chave = ServicoDoBalcao.ChaveDoAtendimento(agendamento);
        var titulos = await a.Banco().Set<Titulo>().Include(t => t.Parcelas).Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null).ToListAsync();
        return titulos.SingleOrDefault()?.Parcelas.Single().Valor;
    }

    [FatoComBanco]
    public async Task Retorno_dentro_do_prazo_da_especialidade_sai_gratis_no_Agendar_na_conta_e_no_balcao_e_fora_dele_cobra_o_preco_do_retorno()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var consultas = a.Servico<IConsultasDaAgenda>();
        var balcao = a.Servico<IServicoDoBalcao>();

        // A consulta de Cardiologia com uma profissional da Clínica geral: o preço é o da Cardiologia (o serviço escolhido), não o geral.
        (await consultas.PrecoPrevistoAsync(c.Profissional, TipoDeAgendamento.Consulta, c.ConsultaCardio, Hoje.AddDays(1))).Should().Be(300m);
        var consulta = await MarcarAsync(c, c.Paciente, Hoje.AddDays(1), 9, TipoDeAgendamento.Consulta, c.ConsultaCardio);
        (await PrevistaAsync(a, consulta)).Should().Be(300m, "a conta prevista lê o mesmo catálogo do Agendar");

        // Retorno em 20 dias: dentro dos 30 da Cardiologia. O Agendar diz grátis; não nasce conta; o balcão da chegada cobra zero.
        var gratis = await consultas.RetornoGratisAsync(c.Paciente, c.Profissional, c.ConsultaCardio, Hoje.AddDays(20));
        gratis.Should().NotBeNull();
        gratis!.ConsultaEm.Should().Be(Hoje.AddDays(1));
        gratis.Ate.Should().Be(Hoje.AddDays(31));
        var retorno = await MarcarAsync(c, c.Paciente, Hoje.AddDays(20), 9, TipoDeAgendamento.Retorno, c.ConsultaCardio);
        var marcado = await a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == retorno);
        marcado.Tipo.Should().Be(TipoDeAgendamento.Retorno, "a consulta da especialidade marcada como retorno fica Retorno");
        marcado.TipoDeAtendimentoId.Should().Be(c.ConsultaCardio);
        (await PrevistaAsync(a, retorno)).Should().BeNull("retorno grátis não gera conta a receber");
        (await balcao.CobrancaAsync(retorno))!.ValorSugerido.Should().Be(0m, "na chegada, o balcão não cobra o retorno grátis");

        // Fora do prazo (40 dias): o preço do retorno da Cardiologia.
        (await consultas.RetornoGratisAsync(c.Paciente, c.Profissional, c.ConsultaCardio, Hoje.AddDays(40))).Should().BeNull();
        var tarde = await MarcarAsync(c, c.Paciente, Hoje.AddDays(40), 9, TipoDeAgendamento.Retorno, c.ConsultaCardio);
        (await PrevistaAsync(a, tarde)).Should().Be(150m);

        // Sem consulta da especialidade (outro paciente): cobrado.
        var semConsulta = await MarcarAsync(c, c.OutroPaciente, Hoje.AddDays(20), 10, TipoDeAgendamento.Retorno, c.ConsultaCardio);
        (await PrevistaAsync(a, semConsulta)).Should().Be(150m);

        // Dermatologia com 0 dias: o retorno é sempre cobrado, mesmo logo depois da consulta.
        await MarcarAsync(c, c.Paciente, Hoje.AddDays(2), 9, TipoDeAgendamento.Consulta, c.ConsultaDermato);
        var retornoDermato = await MarcarAsync(c, c.Paciente, Hoje.AddDays(5), 9, TipoDeAgendamento.Retorno, c.ConsultaDermato);
        (await PrevistaAsync(a, retornoDermato)).Should().Be(120m);

        // A consulta cancelada não dá direito: o retorno passa a ser cobrado.
        (await a.Servico<IServicoDaAgenda>().CancelarAsync(consulta, "Paciente pediu (teste)")).Sucesso.Should().BeTrue();
        (await consultas.RetornoGratisAsync(c.Paciente, c.Profissional, c.ConsultaCardio, Hoje.AddDays(20))).Should().BeNull();
    }

    [FatoComBanco]
    public async Task Consulta_nova_garante_a_especialidade_sem_duplicar_e_o_retorno_zero_grava_zero()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        var db = a.Banco();
        var antiga = EspecialidadeDaClinica.Criar("Pediatria", null, 3, Gestora, DateTimeOffset.UnixEpoch);
        antiga.Desativar(Gestora, DateTimeOffset.UnixEpoch);
        db.Add(antiga);
        await db.SaveChangesAsync();

        var dados = a.Servico<CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro>();
        var achada = await CatalogoDeEspecialidades.GarantirAsync(dados, "  pediatria ", Gestora, DateTimeOffset.UnixEpoch);
        var nova = await CatalogoDeEspecialidades.GarantirAsync(dados, "Neurologia", Gestora, DateTimeOffset.UnixEpoch);
        nova.DefinirRetorno(0, Gestora, DateTimeOffset.UnixEpoch);
        await dados.SalvarAsync();

        achada.Id.Should().Be(antiga.Id, "a mesma especialidade, sem diferença de caixa nem de espaço");
        var lidas = await a.Banco().Set<EspecialidadeDaClinica>().AsNoTracking().ToListAsync();
        lidas.Should().HaveCount(2);
        lidas.Single(e => e.Nome == "Pediatria").Ativa.Should().BeTrue("a desativada volta ao ser escolhida na consulta nova");
        lidas.Single(e => e.Nome == "Pediatria").RetornoGratisEmDias.Should().Be(EspecialidadeDaClinica.RetornoGratisPadrao);
        lidas.Single(e => e.Nome == "Neurologia").RetornoGratisEmDias.Should().Be(0, "o 0 (retorno cobrado) grava 0, não cai no padrão do banco");
        lidas.Single(e => e.Nome == "Neurologia").Ordem.Should().Be(4, "a nova vai para o fim da lista");

        var recusa = () => nova.DefinirRetorno(366, Gestora, DateTimeOffset.UnixEpoch);
        recusa.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("retornoGratisEmDias");
    }
}
