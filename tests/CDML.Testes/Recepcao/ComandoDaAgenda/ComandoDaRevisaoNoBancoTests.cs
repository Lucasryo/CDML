using System.Reflection;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.ComandoDaAgenda;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Recepcao.ComandoDaAgenda;

/// <summary>
/// v115, achados da revisão do PR #24 no comando da agenda que dependem do banco (PostgreSQL de verdade; quinta, 12/11/2026, 10h;
/// dados fictícios): o nome parecido nunca vem escolhido sozinho; a especialidade da frase separa e confere o profissional; o encaixe
/// fora do horário da clínica vai dito. Prova negativa (feita): sem cada conserto no serviço, o teste dele cai.
/// </summary>
public class ComandoDaRevisaoNoBancoTests
{
    /// <summary>A busca de sempre, menos a resposta: devolve um paciente marcado como parecido (a busca parecida precisa do pg_trgm).</summary>
    public class SoParecido : DispatchProxy
    {
        public IServicoDePacientes Real { get; set; } = null!;

        public PacienteNaLista? Parecido { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod!.Name == nameof(IServicoDePacientes.BuscarAsync) && Parecido is { } p
                ? Task.FromResult<IReadOnlyList<PacienteNaLista>>([p])
                : targetMethod.Invoke(Real, args);
    }

    [FatoComBanco]
    public async Task O_paciente_de_nome_parecido_nunca_vem_escolhido_sozinho()
    {
        var (c, m) = await ComandoDaAgendaNoBancoTests.CenarioAsync();
        await using var a = c.A;
        var busca = DispatchProxy.Create<IServicoDePacientes, SoParecido>();
        ((SoParecido)(object)busca).Real = a.Servico<IServicoDePacientes>();
        ((SoParecido)(object)busca).Parecido = new PacienteNaLista(m.Bruna, "Bruna Teles Fictícia", "Bruna Teles Fictícia", null, null, null, null, null, false, Parecido: true);
        var servico = new ServicoDoComandoDaAgenda(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, a.Servico<IConsultasDaAgenda>(), busca);

        var r = (await servico.ResolverAsync("marcar Bruna Tekes amanhã 14h com Dra. Exemplo"))!;
        r.Entendido[1].Should().Be("“Bruna Tekes”", "o nome não é dado como achado");
        var o = r.Opcoes.Should().ContainSingle().Subject;
        o.Preenchimento.Conferir[0].Should().Be(new ConferenciaDoComando("Paciente: Bruna Teles Fictícia", "nome parecido com “Bruna Tekes”, não igual: confira se é a pessoa", false));

        var d = (await servico.ResolverAsync("desmarcar Bruna Tekes de amanhã"))!;
        d.Opcoes.Should().ContainSingle().Which.Preenchimento.Conferir[0].Ok.Should().BeFalse("desmarcar o horário de um nome só parecido pede conferência");
    }

    [FatoComBanco]
    public async Task A_especialidade_da_frase_separa_os_profissionais_de_mesmo_nome_e_confere_o_escolhido()
    {
        var (c, m) = await ComandoDaAgendaNoBancoTests.CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Renata Gestora", UsuarioFalso.TodasAsPermissoes);
        var cadastros = a.Servico<IServicoDeCadastrosDoFaturamento>();
        (await cadastros.CriarProfissionalAsync(new DadosDoProfissional("Dra. Lia Clínica Fictícia", "CRM", "654401", "SP", "225141", "Clínica geral"))).Sucesso.Should().BeTrue();
        (await cadastros.CriarProfissionalAsync(new DadosDoProfissional("Dra. Lia Pele Fictícia", "CRM", "654402", "SP", "225135", "Dermatologia"))).Sucesso.Should().BeTrue();
        a.Usuario.Entrar("Joana Recepção", BalcaoNoBancoTests.DaRecepcao);
        var servico = a.Servico<IServicoDoComandoDaAgenda>();

        var duas = (await servico.ResolverAsync("marcar Bruna Teles amanhã 14h com Dra Lia dermatologia"))!;
        duas.Opcoes.Single().Preenchimento.Conferir.Should().Contain(x => x.Texto == "Profissional: Dra. Lia Pele Fictícia" && x.Ok);

        var errada = (await servico.ResolverAsync("marcar Bruna Teles amanhã 14h com Dr Caio clínica geral"))!;
        errada.Opcoes.Single().Preenchimento.Conferir.Should().Contain(new ConferenciaDoComando("Dr. Caio Pele Fictício não é de Clínica geral",
            "no cadastro: Dermatologia. Confira o profissional", false));

        var semNome = (await servico.ResolverAsync("marcar Bruna Teles amanhã 14h com Dr Ninguém dermatologia"))!;
        semNome.Opcoes.Single().Preenchimento.ProfissionalId.Should().BeNull("dois de dermatologia: em branco, para escolher");
        _ = m;
    }

    [FatoComBanco]
    public async Task O_encaixe_fora_do_horario_da_clinica_vai_dito_para_conferir()
    {
        var (c, m) = await ComandoDaAgendaNoBancoTests.CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IServicoDoComandoDaAgenda>();

        var tarde = (await servico.ResolverAsync("encaixe Bruna Teles amanhã 20h com Dr Caio"))!;
        tarde.Opcoes.Single().Preenchimento.Conferir.Should().Contain(new ConferenciaDoComando("20:00 está fora do horário da clínica (07:00 às 19:00)",
            "o encaixe pode, mas confira com o profissional", false));
        var domingo = (await servico.ResolverAsync("encaixe Bruna Teles 15/11 10h com Dr Caio"))!;
        domingo.Opcoes.Single().Preenchimento.Conferir.Should().Contain(x => x.Texto == "A clínica não abre domingo" && !x.Ok);
        var dentro = (await servico.ResolverAsync("encaixe Bruna Teles amanhã 9h com Dr Caio"))!;
        dentro.Opcoes.Single().Preenchimento.Conferir.Should().NotContain(x => x.Texto.Contains("fora do horário", StringComparison.Ordinal));
        _ = m;
    }
}
