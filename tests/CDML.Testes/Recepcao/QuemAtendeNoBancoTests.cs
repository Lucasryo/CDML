using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Implantacao;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v89 (dono, 28/11/2026): o "Quem atende" da especialidade vira escolha de profissionais cadastrados (vários). O texto que a clínica
/// já escreveu liga sozinho quando o nome bate com UM profissional (sem maiúscula, acento, "Dr."/"Dra." nem espaço); o resto fica
/// "a ligar" e vira passo do Termine a configuração. A contagem e o Agendar passam a usar a ligação. Hoje: sexta, 27/11. Fictícios.
/// </summary>
public class QuemAtendeNoBancoTests
{
    private static readonly (Guid Id, string Nome)[] Equipe =
    [
        (Guid.Parse("10000000-0000-0000-0000-000000000001"), "Dra. Ana Clara Exemplo"),
        (Guid.Parse("10000000-0000-0000-0000-000000000002"), "Dr. Bruno Fictício Lima"),
        (Guid.Parse("10000000-0000-0000-0000-000000000003"), "Dr. Bruno Fictício Souza"),
    ];

    [Theory]
    [InlineData("ana clara exemplo", 1, 0)]
    [InlineData("DRA. ÁNA  CLÁRA EXEMPLO", 1, 0)]
    [InlineData("Dr Bruno Fictício Lima, Dra. Ana Clara Exemplo", 2, 0)]
    [InlineData("Bruno Fictício", 0, 1)]
    [InlineData("Carlos Inventado", 0, 1)]
    public void O_nome_liga_so_quando_bate_com_um_profissional(string texto, int ligados, int sobra)
    {
        var (l, s) = NomesDeQuemAtende.Ligar(texto, Equipe);
        l.Should().HaveCount(ligados);
        s.Should().HaveCount(sobra, "ambíguo (dois Brunos) ou desconhecido não liga: fica a ligar");
    }

    private static async Task<(AmbienteComBanco A, Guid Ana, Guid Bruno)> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 11, 27));
        await a.PlanoInicialAsync();
        a.Usuario.Entrar("Gerente Exemplo", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDasEspecialidades.Configurar, PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.ConfigurarAgenda]);
        var fat = a.Servico<IServicoDeCadastrosDoFaturamento>();
        var ana = (await fat.CriarProfissionalAsync(new DadosDoProfissional("Dra. Ana Clara Exemplo", "CRM", "800101", "SP", "225125"))).Valor;
        var bruno = (await fat.CriarProfissionalAsync(new DadosDoProfissional("Dr. Bruno Fictício Lima", "CRM", "800102", "SP", "225125"))).Valor;
        var esp = a.Servico<IServicoDeEspecialidades>();
        (await esp.CriarAsync(new DadosDaEspecialidade("Dermatologia", "ana clara exemplo", 10))).Sucesso.Should().BeTrue();
        (await esp.CriarAsync(new DadosDaEspecialidade("Pediatria", "Pediatra", 20))).Sucesso.Should().BeTrue();
        (await esp.CriarAsync(new DadosDaEspecialidade("Nutrição", "Carlos Inventado", 30))).Sucesso.Should().BeTrue();
        return (a, ana, bruno);
    }

    [FatoComBanco]
    public async Task A_ligacao_automatica_liga_uma_vez_com_trilha_e_o_que_nao_bate_vira_passo_do_Termine()
    {
        var (a, ana, _) = await CenarioAsync();
        await using var _a = a;
        (await LigacaoAutomaticaDasEspecialidades.RodarAsync(a.Servico<IDadosDoFinanceiro>(), a.Relogio.Agora)).Should().Be(3);
        (await LigacaoAutomaticaDasEspecialidades.RodarAsync(a.Servico<IDadosDoFinanceiro>(), a.Relogio.Agora)).Should().Be(0, "idempotente: não confere de novo");
        (await a.Banco().Set<ProfissionalDaEspecialidade>().AsNoTracking().CountAsync()).Should().Be(1, "rodar duas vezes não duplica a ligação");
        (await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().CountAsync(r => r.Acao == "especialidade.quem-atende-ligado")).Should().Be(3);

        var lista = await a.Servico<IServicoDeEspecialidades>().ListarAsync();
        var derma = lista.Single(e => e.Nome == "Dermatologia");
        derma.Profissionais.Should().Be(1, "a contagem usa a ligação (antes dava 0 com o texto)");
        derma.Ligados.Should().Equal(ana);
        derma.NomesQueAtendem.Should().Equal(["Dra. Ana Clara Exemplo"], "v90: a lista mostra quem atende (o título livre saiu)");
        lista.Single(e => e.Nome == "Pediatria").NomesQueAtendem.Should().BeEmpty("sem ninguém, a tela diz \"Ninguém ligado\"");
        lista.Single(e => e.Nome == "Pediatria").FaltaLigar.Should().BeFalse("título de uma palavra não é nome de pessoa");
        var nutricao = lista.Single(e => e.Nome == "Nutrição");
        nutricao.FaltaLigar.Should().BeTrue();
        nutricao.TextoALigar.Should().Be("Carlos Inventado");

        var passo = RoteiroDaPrimeiraConfiguracao.Avaliar(new FatosDaClinica([], 2, 0, 1, 0, 1, true, [], 1, EspecialidadesALigar: lista.Count(e => e.FaltaLigar)))
            .Passos.Single(p => p.Id == RoteiroDaPrimeiraConfiguracao.QuemAtende);
        passo.Pronto.Should().BeFalse();
        passo.Frase.Should().StartWith("1 especialidade com o nome de quem atende escrito à mão");

        // Dispensar tira a pendência (prova negativa do passo: com 0, fica pronto).
        (await a.Servico<IServicoDeEspecialidades>().DispensarLigacaoAsync(nutricao.EspecialidadeId, true)).Sucesso.Should().BeTrue();
        var depois = await a.Servico<IServicoDeEspecialidades>().ListarAsync();
        depois.Count(e => e.FaltaLigar).Should().Be(0);
        RoteiroDaPrimeiraConfiguracao.Avaliar(new FatosDaClinica([], 2, 0, 1, 0, 1, true, [], 1, EspecialidadesALigar: 0))
            .Passos.Single(p => p.Id == RoteiroDaPrimeiraConfiguracao.QuemAtende).Pronto.Should().BeTrue();
    }

    [FatoComBanco]
    public async Task Escolher_quem_atende_liga_varios_e_o_Agendar_acha_o_horario_pela_especialidade_ligada()
    {
        var (a, ana, bruno) = await CenarioAsync();
        await using var _a = a;
        var esp = a.Servico<IServicoDeEspecialidades>();
        var nutricao = (await esp.ListarAsync()).Single(e => e.Nome == "Nutrição");
        (await esp.AlterarAsync(nutricao.EspecialidadeId, new DadosDaEspecialidade("Nutrição", null, 30, [ana, bruno]))).Sucesso.Should().BeTrue();
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(12, 0))).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(bruno, 30, turnos, null, null))).Sucesso.Should().BeTrue();

        var lida = (await esp.ListarAsync()).Single(e => e.Nome == "Nutrição");
        lida.Profissionais.Should().Be(2);
        // A escolha "Quem atende" e o Agendar leem a MESMA fonte (os profissionais ativos da agenda, QA v89): todo ligado está lá, com a especialidade.
        var daAgenda = await a.Servico<IConsultasDaRecepcao>().ProfissionaisAsync();
        lida.Ligados.Should().BeSubsetOf(daAgenda.Select(p => p.ProfissionalId));
        daAgenda.Count(p => p.Atende("Nutrição")).Should().Be(lida.Profissionais, "a contagem da especialidade é a de quem o Agendar oferece");
        lida.FaltaLigar.Should().BeFalse("escolher na tela resolve o texto antigo");

        var achados = await a.Servico<IConsultasDaAgenda>().ProximosHorariosAsync(new BuscaDeHorario(null, "Nutrição", null, new DateOnly(2026, 11, 30)));
        // v91: sem grade, os dois ligados atendem no horário da clínica.
        achados.Should().NotBeEmpty().And.OnlyContain(h => h.ProfissionalId == bruno || h.ProfissionalId == ana).And.Contain(h => h.ProfissionalId == bruno);

        // Tirar da escolha desliga (a lista é a ligação exata).
        (await esp.AlterarAsync(nutricao.EspecialidadeId, new DadosDaEspecialidade("Nutrição", null, 30, [ana]))).Sucesso.Should().BeTrue();
        (await a.Servico<IConsultasDaAgenda>().ProximosHorariosAsync(new BuscaDeHorario(null, "Nutrição", null, new DateOnly(2026, 11, 30))))
            .Should().NotBeEmpty().And.OnlyContain(h => h.ProfissionalId == ana, "o Bruno saiu da escolha");
    }

    /// <summary>
    /// v90 (Chefe): UMA fonte. A escolha "Quem atende", a linha de apoio, a contagem e o Agendar usam o mesmo conjunto: os ligados +
    /// quem tem a especialidade no cadastro. Desmarcar quem veio pelo cadastro tira a especialidade do cadastro (as duas pontas coerentes).
    /// </summary>
    [FatoComBanco]
    public async Task Escolha_apoio_contagem_e_Agendar_dao_o_mesmo_conjunto_e_desmarcar_desliga_nas_duas_pontas()
    {
        var (a, ana, _) = await CenarioAsync();
        await using var _a = a;
        var esp = a.Servico<IServicoDeEspecialidades>();
        var pediatria = (await esp.ListarAsync()).Single(e => e.Nome == "Pediatria");
        (await esp.AlterarAsync(pediatria.EspecialidadeId, new DadosDaEspecialidade("Pediatria", null, 20, [ana]))).Sucesso.Should().BeTrue();
        // A Carla chega depois, com Pediatria no cadastro (sem ligação): só o cadastro a põe em "Quem atende".
        var fat = a.Servico<IServicoDeCadastrosDoFaturamento>();
        var carla = (await fat.CriarProfissionalAsync(new DadosDoProfissional("Dra. Carla Exemplo Pediatra", "CRM", "800103", "SP", "225124", "Pediatria"))).Valor;

        async Task<(EspecialidadeNaTela Lida, List<ProfissionalNaAgenda> DoAgendar)> LerAsync() =>
            ((await esp.ListarAsync()).Single(e => e.Nome == "Pediatria"),
             (await a.Servico<IConsultasDaRecepcao>().ProfissionaisAsync()).Where(p => p.Atende("Pediatria")).ToList());

        var (lida, doAgendar) = await LerAsync();
        lida.Ligados.Should().Equal(ana);
        lida.QuemAtende.Should().BeEquivalentTo([ana, carla]);
        lida.Profissionais.Should().Be(2).And.Be(doAgendar.Count, "a contagem é o número do Agendar");
        lida.NomesQueAtendem.Should().Equal(doAgendar.Select(p => p.Nome).Order(StringComparer.Create(new System.Globalization.CultureInfo("pt-BR"), true)), "o apoio dá os nomes do Agendar");

        lida.NomesQueAtendem.Should().Contain("Dra. Carla Exemplo Pediatra", "prova negativa do apoio antigo (só os ligados): a Carla do cadastro sumiria");

        // Desmarcar a Ana (ligada) tira só a ligação; a Carla, marcada, fica (e ganha a ligação).
        (await esp.AlterarAsync(pediatria.EspecialidadeId, new DadosDaEspecialidade("Pediatria", null, 20, [carla]))).Sucesso.Should().BeTrue();
        (lida, doAgendar) = await LerAsync();
        lida.NomesQueAtendem.Should().Equal("Dra. Carla Exemplo Pediatra");
        doAgendar.Select(p => p.ProfissionalId).Should().Equal(carla);

        // Desmarcar quem veio pelo cadastro desliga nas duas pontas: o cadastro perde a especialidade, com trilha, e o Agendar não a oferece.
        (await esp.AlterarAsync(pediatria.EspecialidadeId, new DadosDaEspecialidade("Pediatria", null, 20, []))).Sucesso.Should().BeTrue();
        (lida, doAgendar) = await LerAsync();
        lida.QuemAtende.Should().BeEmpty();
        lida.Profissionais.Should().Be(0);
        doAgendar.Should().BeEmpty();
        (await a.Banco().Set<ProfissionalDaClinica>().AsNoTracking().SingleAsync(p => p.Id == carla)).Especialidade.Should().BeNull();
        (await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().CountAsync(r => r.Acao == "profissional.especialidade-tirada")).Should().Be(1);
    }
}
