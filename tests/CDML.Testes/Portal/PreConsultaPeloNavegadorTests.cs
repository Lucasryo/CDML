using CDML.Aplicacao.Acesso;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using CDML.Infraestrutura.Persistencia;
using CDML.Testes.Acesso;
using CDML.Testes.Acesso.Apoio;
using CDML.Web.Portal.Paginas;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Portal;

/// <summary>
/// v111, a conversa da pré-consulta pelas páginas de verdade do portal (HTTP, cookie próprio, antiforgery), sobre PostgreSQL: o
/// botão na consulta, uma pergunta por tela, pular, voltar, salvar e continuar depois, o resumo e "Enviar ao médico"; a página não
/// fica em cache; e outra paciente, com a sessão dela, não abre nem altera a pré-consulta alheia. Dados fictícios.
/// </summary>
public class PreConsultaPeloNavegadorTests
{
    private const string Ana = "ana.preparo@exemplo.invalid";
    private const string Bia = "bia.preparo@exemplo.invalid";
    private const string Provisoria = "Prov!soria2345Ab";
    private const string Nova = "minha frase de sol de verao";

    private sealed record Semente(Guid ConsultaDaAna, Guid ConsultaDaBia, Guid ConsultaDistante);

    private static async Task<Semente> SemearAsync(HospedeiroDeTeste hospedeiro)
    {
        using var escopo = hospedeiro.Servicos.CreateScope();
        var banco = escopo.ServiceProvider.GetRequiredService<BancoCdml>();
        var hash = escopo.ServiceProvider.GetRequiredService<IHashDeSenha>();
        var agora = hospedeiro.Relogio.Agora;
        var amanha = DateOnly.FromDateTime(agora.DateTime).AddDays(1);
        var autor = new Autor(null, "Joana Recepção");
        var medica = ProfissionalDaClinica.Criar("Dra. Exemplo Preparo", "CRM", "000000", "SP", "225125", null, null, agora);
        var ana = Contraparte.Criar(TipoDeContraparte.Paciente, "Ana Fictícia Preparo", null, agora);
        var bia = Contraparte.Criar(TipoDeContraparte.Paciente, "Bia Fictícia Preparo", null, agora);
        var daAna = Agendamento.Marcar(ana.Id, medica.Id, amanha, new TimeOnly(9, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, autor, agora);
        var daBia = Agendamento.Marcar(bia.Id, medica.Id, amanha, new TimeOnly(10, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, autor, agora);
        var distante = Agendamento.Marcar(ana.Id, medica.Id, amanha.AddDays(20), new TimeOnly(9, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, autor, agora);
        banco.AddRange(medica, ana, bia);
        banco.Add(AcessoDoPaciente.Criar(ana.Id, Ana, hash.Calcular(Provisoria), "Joana Recepção", agora));
        banco.Add(AcessoDoPaciente.Criar(bia.Id, Bia, hash.Calcular(Provisoria), "Joana Recepção", agora));
        await banco.SaveChangesAsync();
        banco.AddRange(daAna, daBia, distante);
        await banco.SaveChangesAsync();
        return new Semente(daAna.Id, daBia.Id, distante.Id);
    }

    private static async Task EntrarAsync(NavegadorDeTeste navegador, string usuario)
    {
        await navegador.AbrirAsync("/portal/entrar");
        (await navegador.EnviarAsync("/portal/entrar", ("Dados.Usuario", usuario), ("Dados.Senha", Provisoria))).Destino.Should().Be("/portal/nova-senha");
        await navegador.AbrirAsync("/portal/nova-senha");
        (await navegador.EnviarAsync("/portal/nova-senha", ("Dados.Atual", Provisoria), ("Dados.Nova", Nova), ("Dados.Confirmacao", Nova))).Destino.Should().Be("/portal?senha=1");
    }

    private static async Task<PreConsulta?> GravadaAsync(HospedeiroDeTeste hospedeiro, Guid agendamentoId)
    {
        using var escopo = hospedeiro.Servicos.CreateScope();
        return await escopo.ServiceProvider.GetRequiredService<BancoCdml>().Set<PreConsulta>().AsNoTracking().SingleOrDefaultAsync(p => p.AgendamentoId == agendamentoId);
    }

    [FatoComPostgres]
    public async Task Paciente_prepara_a_consulta_uma_pergunta_por_tela_pula_volta_salva_confere_e_envia()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        var s = await SemearAsync(hospedeiro);
        using var navegador = hospedeiro.NovoNavegador();
        var pagina = $"/portal/consultas/preparar/{s.ConsultaDaAna}";

        (await navegador.AbrirAsync(pagina)).Destino.Should().StartWith("/portal/entrar", "sem sessão, a preparação manda para a entrada");
        await EntrarAsync(navegador, Ana);

        // O botão só na consulta que já abriu (até 3 dias antes); a de daqui a 21 dias ainda não.
        var consultas = await navegador.AbrirAsync("/portal/consultas");
        consultas.Html.Should().Contain($"href=\"{pagina}\"").And.Contain("Preparar a consulta").And.NotContain($"/portal/consultas/preparar/{s.ConsultaDistante}");
        var cedo = await navegador.AbrirAsync($"/portal/consultas/preparar/{s.ConsultaDistante}");
        cedo.Html.Should().Contain("A preparação abre 3 dias antes da consulta.").And.NotContain("name=\"Envio.Valor\"");

        // Pergunta 1, sozinha na tela, com o aviso fixo de que não é urgência; sem cache.
        var p1 = await navegador.AbrirAsync(pagina);
        p1.Html.Should().Contain("Pergunta 1 de 6").And.Contain("O que traz você à consulta?").And.Contain(PrepararConsultaNoPortal.NaoEUrgencia)
            .And.NotContain("Desde quando?").And.NotContain("value=\"voltar\"");
        p1.Cache.Should().Contain("no-store");

        // O texto longo demais fica na mesma pergunta, com a frase; nada é gravado.
        var longo = await navegador.EnviarAsync(pagina, ("Envio.Acao", "proximo"), ("Envio.Valor", new string('x', 301)));
        longo.Html.Should().Contain("Escreva em até 300 letras").And.Contain("Pergunta 1 de 6");
        (await GravadaAsync(hospedeiro, s.ConsultaDaAna)).Should().BeNull();

        (await navegador.EnviarAsync(pagina, ("Envio.Acao", "proximo"), ("Envio.Valor", "Dor nas costas"))).Destino.Should().Be($"{pagina}?passo=2");

        // Pular não grava; "Salvar e continuar depois" grava e fica; Voltar grava e volta.
        (await navegador.AbrirAsync($"{pagina}?passo=2")).Html.Should().Contain("Desde quando?").And.Contain("Mais de um ano").And.Contain("value=\"voltar\"");
        (await navegador.EnviarAsync(pagina, ("Envio.Acao", "pular"), ("Envio.Valor", "Semanas"))).Destino.Should().Be($"{pagina}?passo=3");
        await navegador.AbrirAsync($"{pagina}?passo=3");
        (await navegador.EnviarAsync(pagina, ("Envio.Acao", "salvar"), ("Envio.Valor", "Losartana 50 mg"))).Destino.Should().Be($"{pagina}?passo=3&salva=1");
        (await navegador.AbrirAsync($"{pagina}?passo=3&salva=1")).Html.Should().Contain("Respostas salvas").And.Contain("Losartana 50 mg");
        await navegador.AbrirAsync($"{pagina}?passo=4");
        (await navegador.EnviarAsync(pagina, ("Envio.Acao", "proximo"), ("Envio.Valor", "Sim"), ("Envio.Qual", "Dipirona"))).Destino.Should().Be($"{pagina}?passo=5");
        await navegador.AbrirAsync($"{pagina}?passo=5");
        (await navegador.EnviarAsync(pagina, ("Envio.Acao", "voltar"), ("Envio.Valor", "Não"))).Destino.Should().Be($"{pagina}?passo=4");
        (await navegador.AbrirAsync($"{pagina}?passo=4")).Html.Should().Contain("Tem alergia a algum remédio?").And.Contain("value=\"Dipirona\"");

        var rascunho = await GravadaAsync(hospedeiro, s.ConsultaDaAna);
        rascunho!.RespondidaEm.Should().BeNull("ainda é rascunho: o médico não vê");
        rascunho.Lidas().Select(r => r.Chave).Should().BeEquivalentTo([PerguntasDaPreConsulta.Motivo, PerguntasDaPreConsulta.Remedios, PerguntasDaPreConsulta.Alergia, PerguntasDaPreConsulta.Exames]);
        (await navegador.AbrirAsync("/portal/consultas")).Html.Should().Contain("Preparação salva");

        // Voltar depois: abre no resumo, para conferir e enviar.
        var resumo = await navegador.AbrirAsync(pagina);
        resumo.Html.Should().Contain("Confira antes de enviar").And.Contain("Dor nas costas").And.Contain("Sim · Dipirona").And.Contain("Não respondida")
            .And.Contain("Enviar ao médico").And.Contain(PrepararConsultaNoPortal.NaoEUrgencia);
        (await navegador.EnviarAsync(pagina, ("Envio.Acao", "enviar"))).Destino.Should().Be($"{pagina}?passo=7");
        var enviada = await navegador.AbrirAsync($"{pagina}?passo=7");
        enviada.Html.Should().Contain("Enviado ao médico em").And.Contain("Você pode mudar as respostas até a hora da consulta").And.NotContain("value=\"enviar\"");
        enviada.Cache.Should().Contain("no-store");
        (await GravadaAsync(hospedeiro, s.ConsultaDaAna))!.RespondidaEm.Should().NotBeNull();
        (await navegador.AbrirAsync("/portal/consultas")).Html.Should().Contain("Enviada ao médico");

        // Editar depois de enviar continua valendo.
        await navegador.AbrirAsync($"{pagina}?passo=2");
        (await navegador.EnviarAsync(pagina, ("Envio.Acao", "proximo"), ("Envio.Valor", "Semanas"))).Destino.Should().Be($"{pagina}?passo=3");
        (await GravadaAsync(hospedeiro, s.ConsultaDaAna))!.De(PerguntasDaPreConsulta.DesdeQuando)!.Valor.Should().Be("Semanas");
    }

    [FatoComPostgres]
    public async Task Outra_paciente_nao_abre_nem_altera_a_pre_consulta_alheia()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        var s = await SemearAsync(hospedeiro);
        var daAna = $"/portal/consultas/preparar/{s.ConsultaDaAna}";
        using var ana = hospedeiro.NovoNavegador();
        await EntrarAsync(ana, Ana);
        await ana.AbrirAsync(daAna);
        (await ana.EnviarAsync(daAna, ("Envio.Acao", "proximo"), ("Envio.Valor", "Dor nas costas"))).Destino.Should().Be($"{daAna}?passo=2");

        using var bia = hospedeiro.NovoNavegador();
        await EntrarAsync(bia, Bia);
        (await bia.AbrirAsync("/portal/consultas")).Html.Should().NotContain(s.ConsultaDaAna.ToString());
        var negada = await bia.AbrirAsync(daAna);
        negada.Html.Should().Contain("Consulta não encontrada").And.NotContain("Dor nas costas").And.NotContain("name=\"Envio.Valor\"");
        (await bia.AbrirAsync($"{daAna}?passo=7")).Html.Should().Contain("Consulta não encontrada").And.NotContain("Dor nas costas");

        // Com um formulário válido DELA (o token e o nome do formulário da própria consulta), enviado para o endereço da consulta da Ana.
        await bia.AbrirAsync($"/portal/consultas/preparar/{s.ConsultaDaBia}");
        var forjado = await bia.EnviarAsync(daAna, ("Envio.Acao", "proximo"), ("Envio.Valor", "Troquei a resposta alheia"));
        forjado.Destino.Should().BeNull("nada foi gravado: não há para onde seguir");
        forjado.Html.Should().Contain("Consulta não encontrada").And.NotContain("Dor nas costas");
        await bia.AbrirAsync($"/portal/consultas/preparar/{s.ConsultaDaBia}");
        (await bia.EnviarAsync(daAna, ("Envio.Acao", "enviar"))).Html.Should().Contain("Consulta não encontrada");

        var gravada = await GravadaAsync(hospedeiro, s.ConsultaDaAna);
        (gravada!.RespondidaEm, gravada.De(PerguntasDaPreConsulta.Motivo)!.Valor).Should().Be((null, "Dor nas costas"));
        (await GravadaAsync(hospedeiro, s.ConsultaDaBia)).Should().BeNull("o envio forjado também não cria nada na consulta dela");
    }
}
