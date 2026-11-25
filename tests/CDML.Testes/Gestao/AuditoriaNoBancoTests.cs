using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Gestao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Gestao;

/// <summary>
/// Gestão › Auditoria (dono, 25/11/2026), no PostgreSQL: as três trilhas (ações, leituras do prontuário, acesso) numa linha do tempo
/// paginada no banco, com os filtros (área, pessoa, paciente, texto sem acento), o texto sem conteúdo clínico, o "antes → depois",
/// a exportação que fica na trilha e a recusa sem a permissão.
/// </summary>
public sealed class AuditoriaNoBancoTests
{
    private static readonly Guid Joana = Guid.NewGuid();
    private static readonly Guid Renata = Guid.NewGuid();
    private static readonly Guid Doutora = Guid.NewGuid();

    private sealed record Cenario(AmbienteComBanco A, DateOnly Ontem, Guid Paciente);

    /// <summary>Ontem: 13 linhas (11 ações, 1 leitura, 2 do acesso, menos a de hoje que fica fora); hoje, uma ação a mais.</summary>
    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync();
        a.Usuario.EntrarComoGestor();
        var paciente = await a.ContraparteAsync("Antônio Fictício Lima");
        var ontem = a.Relogio.Hoje.AddDays(-1);
        DateTimeOffset As(int h, int m) => new DateTimeOffset(ontem.ToDateTime(new TimeOnly(h, m)), TimeSpan.FromHours(-3)).ToUniversalTime();
        var banco = a.Banco();
        Autor Quem(Guid id, string nome) => new(id, nome);
        banco.Add(RegistroDeAuditoria.Novo("agenda.marcado", "Agendamento", Guid.NewGuid(), "Consulta marcada para as 14:00", null, Quem(Joana, "Joana Recepção"), As(8, 0)));
        banco.Add(RegistroDeAuditoria.Novo("movimento.estornado", "Movimento", Guid.NewGuid(), "Estorno de R$ 10,00 do recebimento", "Lançado em dobro", Quem(Renata, "Renata Gestora"), As(8, 10)));
        banco.Add(RegistroDeAuditoria.Novo("recurso.mudou", "RegraDeRecurso", Guid.NewGuid(), "Ditado em Clínica: ligado → desligado", "A clínica pediu", Quem(Renata, "Renata Gestora"), As(8, 20)));
        banco.Add(RegistroDeAuditoria.Novo("consultorio.kit-aplicado", "AtendimentoClinico", Guid.NewGuid(), "Kit \"Hipertensão\" aplicado como rascunho (receita); nada emitido", null,
            Quem(Doutora, "Dra. Exemplo"), As(8, 30)));
        banco.Add(RegistroDeAuditoria.Novo("contraparte.alterada", nameof(Contraparte), paciente, "Cadastro de Antônio Fictício Lima alterado", null, Quem(Joana, "Joana Recepção"), As(8, 40)));
        for (var i = 0; i < 5; i++)
        {
            banco.Add(RegistroDeAuditoria.Novo("agenda.confirmado", "Agendamento", Guid.NewGuid(), $"Confirmado pelo telefone ({i + 1})", null, Quem(Joana, "Joana Recepção"), As(7, i * 10)));
        }

        banco.Add(LeituraDoProntuario.Registrar(paciente, OndeFoiLido.Atendimento, Guid.NewGuid(), "Atendimento de 10/11/2026", Quem(Doutora, "Dra. Exemplo"), As(8, 50)));
        banco.Add(new EventoDeAcesso(As(9, 0), TipoDeEventoDeAcesso.Entrou, Joana, "joana@clinica.exemplo", Joana, "Entrada com senha e código", null));
        banco.Add(new EventoDeAcesso(As(9, 10), TipoDeEventoDeAcesso.SenhaTrocada, Renata, "renata@clinica.exemplo", Renata, string.Empty, null));
        banco.Add(RegistroDeAuditoria.Novo("agenda.marcado", "Agendamento", Guid.NewGuid(), "Hoje, fora do período", null, Quem(Joana, "Joana Recepção"), a.Relogio.Agora.ToUniversalTime()));
        await banco.SaveChangesAsync();
        a.Usuario.Entrar("Gerente Exemplo", [PermissoesDaGestao.VerAuditoria]);
        return new Cenario(a, ontem, paciente);
    }

    [FatoComBanco]
    public async Task Linha_do_tempo_junta_acoes_leituras_e_acesso_paginada_no_banco()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var auditoria = a.Servico<IConsultasDaAuditoria>();

        var primeira = await auditoria.ListarAsync(new FiltroDaAuditoria(c.Ontem, c.Ontem, PorPagina: 10));
        primeira.Total.Should().Be(13, "10 ações, 1 leitura e 2 do acesso de ontem; a de hoje fica fora");
        primeira.Paginas.Should().Be(2);
        primeira.Itens.Select(l => l.Quando).Should().BeInDescendingOrder();
        primeira.Itens.Take(3).Select(l => l.Fonte).Should().Equal(FonteDaAuditoria.Acesso, FonteDaAuditoria.Acesso, FonteDaAuditoria.LeituraDoProntuario);
        primeira.Itens[0].Texto.Should().Be("Trocou a senha");
        primeira.Itens[1].Texto.Should().StartWith("Entrou").And.Contain("Entrada com senha e código");
        (primeira.Itens[2].Texto, primeira.Itens[2].Paciente).Should().Be(("Abriu o atendimento · Atendimento de 10/11/2026", "Antônio Fictício Lima"));
        var segunda = await auditoria.ListarAsync(new FiltroDaAuditoria(c.Ontem, c.Ontem, Pagina: 2, PorPagina: 10));
        segunda.Itens.Should().HaveCount(3).And.OnlyContain(l => l.Acao == "agenda.confirmado");
        segunda.Itens.Select(l => l.Chave).Should().NotIntersectWith(primeira.Itens.Select(l => l.Chave));

        // O texto clínico não aparece; o "antes → depois" e o motivo, sim.
        var kit = primeira.Itens.Single(l => l.Acao == "consultorio.kit-aplicado");
        kit.Texto.Should().Be("Kit aplicado como rascunho no atendimento").And.NotContain("Hipertens");
        var recurso = primeira.Itens.Single(l => l.Acao == "recurso.mudou");
        (recurso.Antes, recurso.Depois, recurso.Motivo).Should().Be(("ligado", "desligado", "A clínica pediu"));
        primeira.Itens.Single(l => l.Acao == "contraparte.alterada").Paciente.Should().Be("Antônio Fictício Lima");
    }

    [FatoComBanco]
    public async Task Filtros_por_area_pessoa_paciente_e_texto_sem_acento()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var auditoria = a.Servico<IConsultasDaAuditoria>();
        Task<PaginaDaAuditoria> Listar(AreaDaAuditoria? area = null, Guid? usuario = null, Guid? paciente = null, string? busca = null) =>
            auditoria.ListarAsync(new FiltroDaAuditoria(c.Ontem, c.Ontem, usuario, area, paciente, busca, PorPagina: 50));

        (await Listar(AreaDaAuditoria.Estornos)).Itens.Should().ContainSingle().Which.Motivo.Should().Be("Lançado em dobro");
        (await Listar(AreaDaAuditoria.Acesso)).Itens.Should().HaveCount(2).And.OnlyContain(l => l.Fonte == FonteDaAuditoria.Acesso);
        (await Listar(AreaDaAuditoria.Prontuario)).Itens.Select(l => l.Acao).Should().BeEquivalentTo(["consultorio.kit-aplicado", "prontuario.leitura"]);
        (await Listar(AreaDaAuditoria.Agenda)).Total.Should().Be(6);
        (await Listar(AreaDaAuditoria.Cadastros)).Itens.Select(l => l.Acao).Should().BeEquivalentTo(["recurso.mudou", "contraparte.alterada"]);
        (await Listar(AreaDaAuditoria.Outros)).Total.Should().Be(0);

        (await Listar(usuario: Renata)).Itens.Select(l => l.Acao).Should().BeEquivalentTo(["movimento.estornado", "recurso.mudou", "acesso.SenhaTrocada"]);
        (await Listar(paciente: c.Paciente)).Itens.Select(l => l.Acao).Should().BeEquivalentTo(["contraparte.alterada", "prontuario.leitura"], "o acesso não tem paciente");
        (await Listar(busca: "antonio")).Itens.Should().ContainSingle().Which.Acao.Should().Be("contraparte.alterada");
        (await Listar(busca: "ESTORNO")).Total.Should().Be(1);
        (await Listar(busca: "hipertens")).Total.Should().Be(0, "o texto clínico gravado não entra na busca");
        (await Listar(busca: "joana@")).Itens.Should().ContainSingle().Which.Fonte.Should().Be(FonteDaAuditoria.Acesso);
    }

    [FatoComBanco]
    public async Task Exportar_fica_na_trilha_e_sem_a_permissao_nada_sai()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var auditoria = a.Servico<IConsultasDaAuditoria>();
        var linhas = await auditoria.ExportarAsync(new FiltroDaAuditoria(c.Ontem, c.Ontem, Area: AreaDaAuditoria.Agenda), "CSV");
        linhas.Should().HaveCount(6);
        RegrasDaAuditoria.Csv(linhas).Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Should().HaveCount(7, "o cabeçalho e as 6 linhas");
        var registro = await a.Banco().Set<RegistroDeAuditoria>().SingleAsync(r => r.Acao == "gestao.auditoria-exportada");
        (registro.UsuarioNome, registro.Resumo).Should().Be(("Gerente Exemplo", $"Auditoria exportada em CSV: 6 linhas ({c.Ontem:dd/MM/yyyy} a {c.Ontem:dd/MM/yyyy}, Agenda e recepção)"));

        var longo = () => auditoria.ListarAsync(new FiltroDaAuditoria(c.Ontem.AddDays(-400), c.Ontem));
        (await longo.Should().ThrowAsync<RegraVioladaException>()).Which.Message.Should().Contain("366 dias");
        var fundo = () => auditoria.ListarAsync(new FiltroDaAuditoria(c.Ontem, c.Ontem, Pagina: 1000, PorPagina: 50));
        await fundo.Should().ThrowAsync<RegraVioladaException>();

        a.Usuario.Entrar("Joana Recepção", [CDML.Aplicacao.Recepcao.PermissoesDaRecepcao.Ver]);
        var semPermissao = () => auditoria.ListarAsync(new FiltroDaAuditoria(c.Ontem, c.Ontem));
        await semPermissao.Should().ThrowAsync<UnauthorizedAccessException>();
        var semExportar = () => auditoria.ExportarAsync(new FiltroDaAuditoria(c.Ontem, c.Ontem), "PDF");
        await semExportar.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public void Gerente_nasce_com_a_auditoria_e_a_recepcao_nao()
    {
        var catalogo = new CatalogoDePermissoes([typeof(PermissoesDaGestao)]);
        var ver = catalogo.Achar(PermissoesDaGestao.VerAuditoria)!;
        PerfisDoSistema.Recebe(PerfilDePartida.Gerente, ver).Should().BeTrue();
        PerfisDoSistema.Recebe(PerfilDePartida.Recepcao, ver).Should().BeFalse();
        PerfisDoSistema.Recebe(PerfilDePartida.Profissional, ver).Should().BeFalse();
    }

    [Theory]
    [InlineData("agenda.marcado", AreaDaAuditoria.Agenda)]
    [InlineData("movimento.estornado", AreaDaAuditoria.Estornos)]
    [InlineData("balcao.recebimento-estornado", AreaDaAuditoria.Estornos)]
    [InlineData("titulo.lancado", AreaDaAuditoria.Financeiro)]
    [InlineData("guia.criada", AreaDaAuditoria.Faturamento)]
    [InlineData("consultorio.evolucao", AreaDaAuditoria.Prontuario)]
    [InlineData("crm.enviado", AreaDaAuditoria.Relacionamento)]
    [InlineData("qualquer.coisa", AreaDaAuditoria.Outros)]
    public void Area_vem_do_comeco_do_codigo(string acao, AreaDaAuditoria area) => RegrasDaAuditoria.Area(FonteDaAuditoria.Acao, acao).Should().Be(area);

    [Fact]
    public void Csv_separa_por_ponto_e_virgula_e_neutraliza_formula()
    {
        var linha = new LinhaDaAuditoria("A1", FonteDaAuditoria.Acao, new DateTimeOffset(2026, 11, 25, 13, 0, 0, TimeSpan.Zero), "=SOMA(A1)", null, AreaDaAuditoria.Agenda,
            "agenda.marcado", "Texto; com \"aspas\"", null, null, null, null, null, null, null, null);
        var csv = RegrasDaAuditoria.Csv([linha]).Split("\r\n")[1];
        csv.Should().StartWith("25/11/2026;10:00:00;'=SOMA(A1);Agenda e recepção;Ação;\"Texto; com \"\"aspas\"\"\"");
    }

    [Theory]
    [InlineData("Ditado em Clínica: ligado → desligado", "ligado", "desligado")]
    [InlineData("Usuário de Dra. X: nenhum → 5f0c; e mais", "nenhum", "5f0c")]
    [InlineData("Sem troca nenhuma", null, null)]
    public void Antes_e_depois_sai_da_seta(string texto, string? antes, string? depois) =>
        RegrasDaAuditoria.AntesEDepois(texto).Should().Be((antes, depois));
}
