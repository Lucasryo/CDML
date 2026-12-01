using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Cadastros.Profissionais;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Recepcao;

/// <summary>
/// Rodada v88 (dono, 28/11/2026: "a grade e as opções do profissional deveriam vir já no cadastro"): o guia "Novo profissional"
/// grava quem é, a agenda, o acesso e os valores numa transação só. Se um passo recusa, nada fica pela metade. E o selo do que
/// falta na lista. Hoje é sábado, 28/11/2026 (lição 1 do CI). Dados fictícios.
/// </summary>
public class ProfissionalCompletoNoBancoTests
{
    private static readonly DateOnly Sabado = new(2026, 11, 28);

    private static readonly IReadOnlyList<TurnoInformado> SegASex = RegrasDoProfissionalCompleto.ManhaETarde();

    internal static DadosDoProfissional Quem(string numero = "900101") =>
        new("Psic. Exemplo do Guia", "CRP", numero, "SP", "251510", "Psicologia");

    internal static async Task<(AmbienteComBanco A, Guid Perfil)> AmbienteAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Sabado);
        await a.PlanoInicialAsync();
        await a.EspecialidadesDoCatalogoAsync();
        // O Master (Acesso.Gerenciar): o único que vê e grava o passo Acesso.
        a.Usuario.Entrar("Master Exemplo", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoAcesso.Gerenciar, PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.ConfigurarAgenda,
            PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        var perfil = new Perfil("Consultório", false, PerfilDePartida.Profissional, []);
        var banco = a.Banco();
        banco.Add(perfil);
        await banco.SaveChangesAsync();
        return (a, perfil.Id);
    }

    private static async Task<int> ContarAsync<T>(AmbienteComBanco a, System.Linq.Expressions.Expression<Func<T, bool>> filtro)
        where T : class => await a.Banco().Set<T>().AsNoTracking().CountAsync(filtro);

    [FatoComBanco]
    public async Task Cadastrar_grava_quem_e_agenda_e_acesso_de_uma_vez_e_o_selo_diz_so_o_que_falta()
    {
        var (a, perfil) = await AmbienteAsync();
        await using var _a = a;
        var r = await a.Servico<IServicoDoProfissionalCompleto>().SalvarAsync(new DadosDoProfissionalCompleto(null, Quem(),
            new AgendaInformada(50, SegASex), new AcessoInformado(ComoDarAcesso.CriarAgora, "psic.guia@exemplo.com.br", perfil)));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var g = r.Valor!;
        g.SenhaProvisoria.Should().NotBeNullOrWhiteSpace("a senha provisória aparece uma vez, para o Master passar");
        g.Falta.Should().Be(FaltaNoProfissional.Preco | FaltaNoProfissional.Repasse, "agenda e acesso foram feitos no guia");

        var agenda = await a.Banco().Set<AgendaDoProfissional>().AsNoTracking().SingleAsync(x => x.Id == g.ProfissionalId);
        agenda.Turnos.Should().HaveCount(5);
        agenda.DuracaoEmMinutos.Should().Be(50);
        var usuario = await a.Banco().Set<Usuario>().AsNoTracking().SingleAsync(u => u.Email == "psic.guia@exemplo.com.br");
        agenda.UsuarioId.Should().Be(usuario.Id, "o acesso criado já fica ligado ao profissional");
        usuario.PerfilId.Should().Be(perfil);

        var faltas = await a.Servico<IServicoDoProfissionalCompleto>().FaltasAsync();
        faltas[g.ProfissionalId].Should().Be(FaltaNoProfissional.Preco | FaltaNoProfissional.Repasse);
    }

    [FatoComBanco]
    public async Task Selo_some_quando_a_tabela_tem_preco_da_especialidade_e_ha_regra_de_repasse_vigente()
    {
        var (a, _) = await AmbienteAsync();
        await using var _a = a;
        var id = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(Quem())).Valor;
        var completo = a.Servico<IServicoDoProfissionalCompleto>();
        (await completo.FaltasAsync())[id].Should().Be(FaltaNoProfissional.Acesso | FaltaNoProfissional.Preco | FaltaNoProfissional.Repasse, "v91: a agenda não falta (a grade saiu)");

        (await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Sessão de psicologia", 180m,
            Sabado, Especialidade: "Psicologia"))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeRepasses>().IncluirRegraAsync(new NovaRegraDeRepasse(id, null, null, TipoDeRepasse.Percentual, 50m, BaseDoRepasse.Recebido, Sabado,
            OrigemDaRegra.Particular))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(id, 50, SegASex, null, null))).Sucesso.Should().BeTrue();

        (await a.Servico<IServicoDoProfissionalCompleto>().FaltasAsync())[id].Should().Be(FaltaNoProfissional.Acesso, "só falta o acesso");
        var lido = await a.Servico<IServicoDoProfissionalCompleto>().LerAsync(id);
        lido!.Agenda!.Turnos.Should().HaveCount(5);
        lido.Falta.Should().Be(FaltaNoProfissional.Acesso);
        RegrasDoProfissionalCompleto.Selos(lido.Falta).Select(s => s.Rotulo).Should().Equal("Sem acesso");
    }

    [FatoComBanco]
    public async Task Acesso_recusado_no_passo_3_desfaz_o_profissional_e_a_agenda()
    {
        var (a, perfil) = await AmbienteAsync();
        await using var _a = a;
        // Já existe um acesso com este e-mail: o convite recusa. O profissional e a grade, gravados antes na mesma transação, voltam.
        (await a.Servico<ServicoDeUsuarios>().CriarAsync("Pessoa Exemplo", "ja.existe@exemplo.com.br", perfil)).Ok.Should().BeTrue();
        var r = await a.Servico<IServicoDoProfissionalCompleto>().SalvarAsync(new DadosDoProfissionalCompleto(null, Quem("900202"),
            new AgendaInformada(30, SegASex), new AcessoInformado(ComoDarAcesso.CriarAgora, "ja.existe@exemplo.com.br", perfil)));

        r.Sucesso.Should().BeFalse();
        r.Campo.Should().Be("acesso/email", "a tela abre o passo Acesso e marca o e-mail");
        (await ContarAsync<ProfissionalDaClinica>(a, p => p.NumeroNoConselho == "900202")).Should().Be(0, "nada pela metade: o profissional não fica");
        (await ContarAsync<AgendaDoProfissional>(a, _ => true)).Should().Be(0);
        (await ContarAsync<Usuario>(a, u => u.Email == "ja.existe@exemplo.com.br")).Should().Be(1);
    }

    [FatoComBanco]
    public async Task Agenda_recusada_desfaz_o_profissional_e_o_acesso_ja_criados()
    {
        var (a, perfil) = await AmbienteAsync();
        await using var _a = a;
        // A grade com 7 minutos é recusada (de 5 em 5): o acesso, criado antes dela, também não fica.
        var r = await a.Servico<IServicoDoProfissionalCompleto>().SalvarAsync(new DadosDoProfissionalCompleto(null, Quem("900303"),
            new AgendaInformada(7, SegASex), new AcessoInformado(ComoDarAcesso.CriarAgora, "nao.fica@exemplo.com.br", perfil)));

        r.Sucesso.Should().BeFalse();
        r.Campo.Should().Be("agenda/duracao");
        (await ContarAsync<ProfissionalDaClinica>(a, p => p.NumeroNoConselho == "900303")).Should().Be(0);
        (await ContarAsync<Usuario>(a, u => u.Email == "nao.fica@exemplo.com.br")).Should().Be(0, "o acesso criado no passo 3 volta junto");
    }

    /// <summary>O Financeiro grava o preço e o repasse e depois recusa: tudo volta, inclusive o que ele já tinha gravado.</summary>
    private sealed class ValoresQueRecusam(IServicoDaTabelaDoParticular tabela, IServicoDeRepasses repasses) : IGravacaoDosValoresDoProfissional
    {
        public Task<ValoresDoProfissional> LerAsync(Guid? profissionalId, string? especialidade, CancellationToken ct = default) =>
            Task.FromResult(new ValoresDoProfissional(null, null, null, null));

        public async Task<Resultado> GravarAsync(Guid profissionalId, string? especialidade, ValoresDoProfissional valores, CancellationToken ct = default)
        {
            (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, profissionalId, "Consulta", valores.PrecoDaConsulta ?? 0m, Sabado), ct)).Sucesso.Should().BeTrue();
            (await repasses.IncluirRegraAsync(new NovaRegraDeRepasse(profissionalId, null, null, TipoDeRepasse.Percentual, 40m, BaseDoRepasse.Recebido, Sabado, OrigemDaRegra.Particular), ct))
                .Sucesso.Should().BeTrue();
            return Resultado.Falha("O valor do repasse passa do preço da consulta.", "valorDoRepasse");
        }
    }

    [FatoComBanco]
    public async Task Valores_recusados_no_passo_4_desfazem_tudo_inclusive_preco_e_repasse()
    {
        var (a, perfil) = await AmbienteAsync();
        await using var _a = a;
        await using var escopo = a.Escopos.CreateAsyncScope();
        var sp = escopo.ServiceProvider;
        var servico = new ServicoDoProfissionalCompleto(sp.GetRequiredService<IDadosDoFinanceiro>(), sp.GetRequiredService<IUsuarioAtual>(), sp.GetRequiredService<IRelogio>(),
            sp.GetRequiredService<IServicoDeCadastrosDoFaturamento>(), sp.GetRequiredService<IServicoDaAgenda>(), sp.GetRequiredService<ITransacaoDoBanco>(),
            sp.GetRequiredService<ServicoDeUsuarios>(), new ValoresQueRecusam(sp.GetRequiredService<IServicoDaTabelaDoParticular>(), sp.GetRequiredService<IServicoDeRepasses>()));

        var r = await servico.SalvarAsync(new DadosDoProfissionalCompleto(null, Quem("900404"), new AgendaInformada(30, SegASex),
            new AcessoInformado(ComoDarAcesso.CriarAgora, "valores@exemplo.com.br", perfil), new ValoresDoProfissional(150m, 0m, TipoDeRepasse.ValorFixo, 999m)));

        r.Sucesso.Should().BeFalse();
        r.Campo.Should().Be("valores/valorDoRepasse");
        (await ContarAsync<ProfissionalDaClinica>(a, p => p.NumeroNoConselho == "900404")).Should().Be(0);
        (await ContarAsync<Usuario>(a, u => u.Email == "valores@exemplo.com.br")).Should().Be(0);
        (await ContarAsync<PrecoDoParticular>(a, _ => true)).Should().Be(0);
        (await ContarAsync<RegraDeRepasse>(a, _ => true)).Should().Be(0);
    }

    [FatoComBanco]
    public async Task Editar_sem_mudar_nada_nao_regrava_e_usuario_existente_liga_pelo_passo_acesso()
    {
        var (a, perfil) = await AmbienteAsync();
        await using var _a = a;
        (await a.Servico<ServicoDeUsuarios>().CriarAsync("Psic. Exemplo do Guia", "ja.tem@exemplo.com.br", perfil)).Ok.Should().BeTrue();
        var usuario = await a.Banco().Set<Usuario>().AsNoTracking().SingleAsync(u => u.Email == "ja.tem@exemplo.com.br");
        var criado = await a.Servico<IServicoDoProfissionalCompleto>().SalvarAsync(new DadosDoProfissionalCompleto(null, Quem("900505"), new AgendaInformada(30, SegASex)));
        criado.Sucesso.Should().BeTrue(criado.Mensagem);
        var id = criado.Valor!.ProfissionalId;
        var auditadosAntes = await ContarAsync<RegistroDeAuditoria>(a, x => x.EntidadeId == id);

        var lido = (await a.Servico<IServicoDoProfissionalCompleto>().LerAsync(id))!;
        (await a.Servico<IServicoDoProfissionalCompleto>().SalvarAsync(new DadosDoProfissionalCompleto(id, lido.Quem, lido.Agenda))).Sucesso.Should().BeTrue();
        (await ContarAsync<RegistroDeAuditoria>(a, x => x.EntidadeId == id)).Should().Be(auditadosAntes, "nada mudou: nada se regrava nem se audita");

        var ligado = await a.Servico<IServicoDoProfissionalCompleto>().SalvarAsync(new DadosDoProfissionalCompleto(id, lido.Quem, lido.Agenda,
            new AcessoInformado(ComoDarAcesso.UsuarioExistente, UsuarioId: usuario.Id)));
        ligado.Sucesso.Should().BeTrue(ligado.Mensagem);
        ligado.Valor!.Falta.Should().NotHaveFlag(FaltaNoProfissional.Acesso);
        (await a.Banco().Set<AgendaDoProfissional>().AsNoTracking().SingleAsync(x => x.Id == id)).UsuarioId.Should().Be(usuario.Id);
    }

    [FatoComBanco]
    public async Task Nova_pessoa_que_nao_atende_ganha_so_o_acesso_e_sem_perfil_nada_e_gravado()
    {
        var (a, perfil) = await AmbienteAsync();
        await using var _a = a;
        var servico = a.Servico<IServicoDoProfissionalCompleto>();
        var semPerfil = await servico.CriarAcessoAsync("Rita Recepção Fictícia", "rita@exemplo.com.br", null);
        semPerfil.Sucesso.Should().BeFalse();
        semPerfil.Campo.Should().Be("perfil");
        (await ContarAsync<Usuario>(a, u => u.Email == "rita@exemplo.com.br")).Should().Be(0, "prova negativa: sem o que faz, nada é gravado");

        var r = await a.Servico<IServicoDoProfissionalCompleto>().CriarAcessoAsync("Rita Recepção Fictícia", "Rita@Exemplo.com.br", perfil);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.Email.Should().Be("rita@exemplo.com.br");
        r.Valor.SenhaProvisoria.Should().NotBeNullOrWhiteSpace();
        (await ContarAsync<Usuario>(a, u => u.Email == "rita@exemplo.com.br")).Should().Be(1);
        (await ContarAsync<ProfissionalDaClinica>(a, _ => true)).Should().Be(0, "quem não atende não vira profissional");
        var opcoes = await a.Servico<IServicoDoProfissionalCompleto>().OpcoesDoAcessoAsync();
        opcoes!.Perfis.Should().Contain(p => p.PerfilId == perfil && p.Partida == PerfilDePartida.Profissional);
    }
}
