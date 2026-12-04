using System.Net;
using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Portal;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using CDML.Infraestrutura.Persistencia;
using CDML.Testes.Acesso.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Portal;

/// <summary>
/// v111: "Cheguei" e "Confirmar presença" pelas páginas de verdade do portal (HTTP, cookie do paciente, antiforgery, formulário de
/// servidor sem circuito), sobre PostgreSQL. Quinta, 12/11/2026, 09:00; a Ana tem consulta às 09:30 e outra amanhã; a Bruna, às 10:00.
/// O toque grava o aviso e a página volta pelo endereço (recarregar não envia de novo); o Id da consulta de outra paciente, forjado no
/// envio, responde "não encontrada". Dados fictícios.
/// </summary>
public class AvisosDoPacientePeloNavegadorTests
{
    private const string Usuario = "ana.aviso@exemplo.invalid";
    private const string Provisoria = "Prov!soria2345Ab";
    private const string Nova = "minha frase de sol de verao";

    private sealed record Semente(Guid Ana, Guid DaAna, Guid DaAnaAmanha, Guid DaBruna);

    private static async Task<Semente> SemearAsync(HospedeiroDeTeste hospedeiro)
    {
        using var escopo = hospedeiro.Servicos.CreateScope();
        var banco = escopo.ServiceProvider.GetRequiredService<BancoCdml>();
        var hash = escopo.ServiceProvider.GetRequiredService<IHashDeSenha>();
        var agora = hospedeiro.Relogio.Agora;
        var hoje = hospedeiro.Relogio.Hoje;
        var recepcao = new Autor(null, "Joana Recepção");
        var ana = Contraparte.Criar(TipoDeContraparte.Paciente, "Ana Fictícia Aviso", null, agora);
        var bruna = Contraparte.Criar(TipoDeContraparte.Paciente, "Bruna Fictícia Aviso", null, agora);
        var profissional = ProfissionalDaClinica.Criar("Dra. Exemplo Navegador", "CRM", "765411", "SP", "225125", null, null, agora);
        banco.AddRange(ana, bruna, profissional);
        banco.Add(AcessoDoPaciente.Criar(ana.Id, Usuario, hash.Calcular(Provisoria), "Joana Recepção", agora));
        var daAna = Agendamento.Marcar(ana.Id, profissional.Id, hoje, new TimeOnly(9, 30), 30, TipoDeAgendamento.Consulta, null, false, null, null, recepcao, agora);
        var daAnaAmanha = Agendamento.Marcar(ana.Id, profissional.Id, hoje.AddDays(1), new TimeOnly(9, 30), 30, TipoDeAgendamento.Consulta, null, false, null, null, recepcao, agora);
        var daBruna = Agendamento.Marcar(bruna.Id, profissional.Id, hoje, new TimeOnly(10, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, recepcao, agora);
        banco.AddRange(daAna, daAnaAmanha, daBruna);
        await banco.SaveChangesAsync();
        return new Semente(ana.Id, daAna.Id, daAnaAmanha.Id, daBruna.Id);
    }

    private static async Task EntrarAsync(NavegadorDeTeste navegador)
    {
        await navegador.AbrirAsync("/portal/entrar");
        (await navegador.EnviarAsync("/portal/entrar", ("Dados.Usuario", Usuario), ("Dados.Senha", Provisoria))).Destino.Should().Be("/portal/nova-senha");
        await navegador.AbrirAsync("/portal/nova-senha");
        (await navegador.EnviarAsync("/portal/nova-senha", ("Dados.Atual", Provisoria), ("Dados.Nova", Nova), ("Dados.Confirmacao", Nova))).Destino.Should().Be("/portal?senha=1");
    }

    private static async Task<T> NoBancoAsync<T>(HospedeiroDeTeste hospedeiro, Func<BancoCdml, Task<T>> ler)
    {
        using var escopo = hospedeiro.Servicos.CreateScope();
        return await ler(escopo.ServiceProvider.GetRequiredService<BancoCdml>());
    }

    [FatoComPostgres]
    public async Task Cheguei_pela_pagina_grava_o_aviso_volta_pelo_endereco_e_nao_registra_a_chegada()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        var s = await SemearAsync(hospedeiro);
        using var navegador = hospedeiro.NovoNavegador();
        await EntrarAsync(navegador);

        // 09:00, consulta às 09:30: dentro da janela. O início mostra a consulta de hoje com o "Cheguei" e o "Vou me atrasar".
        var inicio = await navegador.AbrirAsync("/portal");
        inicio.Situacao.Should().Be(HttpStatusCode.OK);
        inicio.Html.Should().Contain("Sua consulta de hoje").And.Contain($"value=\"cheguei:{s.DaAna}\"").And.Contain($"value=\"atraso20:{s.DaAna}\"")
            .And.Contain($"value=\"confirmar:{s.DaAnaAmanha}\"");
        inicio.Html.Should().NotContain($"cheguei:{s.DaAnaAmanha}", "a consulta de amanhã não tem Cheguei").And.NotContain(s.DaBruna.ToString(), "a consulta de outra paciente não aparece");

        // O Id da consulta da Bruna, forjado no envio: "não encontrada", e nada é gravado.
        var forjado = await navegador.EnviarAsync("/portal", ("Aviso.Acao", $"cheguei:{s.DaBruna}"));
        forjado.Html.Should().Contain(ServicoDosAvisosDoPaciente.FraseNaoEncontrada);
        (await NoBancoAsync(hospedeiro, b => b.Set<AvisoDoPaciente>().CountAsync())).Should().Be(0);

        // O toque de verdade: grava e volta pelo endereço (recarregar ou puxar a tela não envia de novo).
        await navegador.AbrirAsync("/portal");
        var toque = await navegador.EnviarAsync("/portal", ("Aviso.Acao", $"cheguei:{s.DaAna}"));
        toque.Destino.Should().Be("/portal");
        var aviso = await NoBancoAsync(hospedeiro, b => b.Set<AvisoDoPaciente>().AsNoTracking().SingleAsync());
        (aviso.AgendamentoId, aviso.PacienteId, aviso.ChegadaAvisadaEm).Should().Be((s.DaAna, s.Ana, (DateTimeOffset?)hospedeiro.Relogio.Agora));
        var agendamento = await NoBancoAsync(hospedeiro, b => b.Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == s.DaAna));
        (agendamento.Situacao, agendamento.ChegouEm).Should().Be((SituacaoDoAgendamento.Agendado, (DateTimeOffset?)null), "quem registra a chegada é a recepção");

        var depois = await navegador.AbrirAsync("/portal");
        depois.Html.Should().Contain("Você avisou que chegou às 09:00. Passe na recepção para confirmar a chegada.");
        depois.Html.Should().NotContain($"cheguei:{s.DaAna}", "um aviso por consulta: o botão some").And.NotContain($"atraso20:{s.DaAna}");

        // Reenviar o mesmo toque (formulário guardado): recusado, e a linha continua uma só.
        (await navegador.EnviarAsync("/portal", ("Aviso.Acao", $"cheguei:{s.DaAna}"))).Html.Should().Contain(RegrasDoAvisoDoPaciente.FraseJaAvisou);
        (await NoBancoAsync(hospedeiro, b => b.Set<AvisoDoPaciente>().CountAsync())).Should().Be(1);

        // Em Consultas, o mesmo bloco, e "Confirmar presença" da consulta de amanhã com um toque.
        var consultas = await navegador.AbrirAsync("/portal/consultas");
        consultas.Html.Should().Contain("Minhas consultas").And.Contain($"value=\"confirmar:{s.DaAnaAmanha}\"");
        (await navegador.AbrirAsync("/portal/consultas?avisado=confirmada")).Html.Should().NotContain("Presença confirmada.",
            "o endereço sozinho não basta: sem consulta confirmada na leitura, a frase não sai");
        (await navegador.EnviarAsync("/portal/consultas", ("Aviso.Acao", $"confirmar:{s.DaAnaAmanha}"))).Destino.Should().Be("/portal/consultas?avisado=confirmada");
        var confirmada = await navegador.AbrirAsync("/portal/consultas?avisado=confirmada");
        confirmada.Html.Should().Contain("Presença confirmada.").And.Contain("Confirmada").And.NotContain($"confirmar:{s.DaAnaAmanha}");
        (await NoBancoAsync(hospedeiro, b => b.Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == s.DaAnaAmanha))).Situacao.Should().Be(SituacaoDoAgendamento.Confirmado);

        // 09:31: passou do horário. O "Cheguei" de quem não avisou some; aqui a Ana já avisou e a frase continua.
        hospedeiro.Relogio.Agora = hospedeiro.Relogio.Agora.AddMinutes(31);
        (await navegador.AbrirAsync("/portal")).Html.Should().Contain("Você avisou que chegou às 09:00").And.NotContain("data-acao=\"cheguei\"");
    }

    [FatoComPostgres]
    public async Task A_rajada_de_envios_e_recusada_com_tente_de_novo_e_o_toque_legitimo_passa_depois()
    {
        // v112: limite de tentativas no próprio servidor (LimiteDeEnviosDoPortal). O relógio do teste fica parado: a janela só anda quando o teste anda.
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        var s = await SemearAsync(hospedeiro);
        using var navegador = hospedeiro.NovoNavegador();
        await EntrarAsync(navegador);
        await navegador.AbrirAsync("/portal");

        for (var i = 0; i < CDML.Web.Portal.LimiteDeEnviosDoPortal.PorPaciente; i++)
        {
            (await navegador.EnviarAsync("/portal", ("Aviso.Acao", $"cheguei:{s.DaBruna}"))).Html.Should().Contain(ServicoDosAvisosDoPaciente.FraseNaoEncontrada,
                $"o envio {i + 1} ainda chega ao serviço");
        }

        var recusado = await navegador.EnviarAsync("/portal", ("Aviso.Acao", $"cheguei:{s.DaAna}"));
        recusado.Html.Should().Contain(CDML.Web.Portal.LimiteDeEnviosDoPortal.Frase).And.NotContain(ServicoDosAvisosDoPaciente.FraseNaoEncontrada);
        (await NoBancoAsync(hospedeiro, b => b.Set<AvisoDoPaciente>().CountAsync())).Should().Be(0, "o envio recusado pelo limite não grava nada");

        hospedeiro.Relogio.Agora = hospedeiro.Relogio.Agora.AddSeconds(61);
        await navegador.AbrirAsync("/portal");
        (await navegador.EnviarAsync("/portal", ("Aviso.Acao", $"cheguei:{s.DaAna}"))).Destino.Should().Be("/portal", "passado um minuto, o toque de verdade grava");
        (await NoBancoAsync(hospedeiro, b => b.Set<AvisoDoPaciente>().CountAsync())).Should().Be(1);
    }
}
