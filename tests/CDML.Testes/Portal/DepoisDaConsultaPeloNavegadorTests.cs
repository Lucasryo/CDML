using System.Net;
using CDML.Aplicacao.Acesso;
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
/// v111 pelas páginas de verdade (HTTP, cookie do portal, antiforgery), sobre PostgreSQL e com dados fictícios: a paciente vê o
/// atalho na consulta realizada, abre o "Depois da consulta", responde "Como foi a consulta?" uma vez e não abre a consulta de
/// outra paciente pelo endereço.
/// </summary>
public class DepoisDaConsultaPeloNavegadorTests
{
    private const string Usuario = "ana.depois@exemplo.invalid";
    private const string Provisoria = "Prov!soria2345Ab";
    private const string Nova = "minha frase de sol de verao";

    private static async Task<(Guid Minha, Guid DeOutra)> SemearAsync(HospedeiroDeTeste hospedeiro)
    {
        using var escopo = hospedeiro.Servicos.CreateScope();
        var banco = escopo.ServiceProvider.GetRequiredService<BancoCdml>();
        var hash = escopo.ServiceProvider.GetRequiredService<IHashDeSenha>();
        var agora = hospedeiro.Relogio.Agora;
        var hoje = hospedeiro.Relogio.Hoje;
        var dra = new Autor(null, "Dra. Exemplo Depois");
        var ana = Contraparte.Criar(TipoDeContraparte.Paciente, "Ana Fictícia Depois", null, agora);
        var bruna = Contraparte.Criar(TipoDeContraparte.Paciente, "Bruna Fictícia Depois", null, agora);
        var profissional = ProfissionalDaClinica.Criar("Dra. Exemplo Depois", "CRM", "654377", "SP", "225125", "Clínica geral", null, agora);
        banco.AddRange(ana, bruna, profissional);
        banco.Add(AcessoDoPaciente.Criar(ana.Id, Usuario, hash.Calcular(Provisoria), "Joana Recepção", agora));
        Agendamento Realizada(Guid paciente, int hora)
        {
            var a = Agendamento.Marcar(paciente, profissional.Id, hoje, new TimeOnly(hora, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, dra, agora);
            a.RegistrarChegada(hoje, dra, agora);
            a.MarcarAtendido(dra, agora);
            banco.Add(a);
            return a;
        }

        var minha = Realizada(ana.Id, 8);
        var deOutra = Realizada(bruna.Id, 9);
        await banco.SaveChangesAsync();
        return (minha.Id, deOutra.Id);
    }

    [FatoComPostgres]
    public async Task Paciente_abre_o_depois_da_consulta_responde_uma_vez_e_nao_abre_a_de_outra()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        var (minha, deOutra) = await SemearAsync(hospedeiro);
        using var navegador = hospedeiro.NovoNavegador();
        await navegador.AbrirAsync("/portal/entrar");
        (await navegador.EnviarAsync("/portal/entrar", ("Dados.Usuario", Usuario), ("Dados.Senha", Provisoria))).Destino.Should().Be("/portal/nova-senha");
        await navegador.AbrirAsync("/portal/nova-senha");
        (await navegador.EnviarAsync("/portal/nova-senha", ("Dados.Atual", Provisoria), ("Dados.Nova", Nova), ("Dados.Confirmacao", Nova))).Destino.Should().Be("/portal?senha=1");

        var consultas = await navegador.AbrirAsync("/portal/consultas");
        consultas.Html.Should().Contain("Ver o que ficou combinado").And.Contain($"/portal/depois/{minha}").And.NotContain(deOutra.ToString());

        var depois = await navegador.AbrirAsync($"/portal/depois/{minha}");
        depois.Situacao.Should().Be(HttpStatusCode.OK);
        depois.Html.Should().Contain("Depois da consulta").And.Contain("Dra. Exemplo Depois").And.Contain("Nada pendente desta consulta.")
            .And.Contain("Como foi a consulta?").And.MatchRegex(@"css/portal-depois(\.[^""./]+)?\.css");

        // Enviar sem nota: a página pede a nota e nada é gravado.
        (await navegador.EnviarAsync($"/portal/depois/{minha}", ("Avaliacao.Comentario", "Gostei"), ("Avaliacao.Acao", "enviar"))).Html
            .Should().Contain("Escolha uma nota de 0 a 10.").And.Contain("Gostei");
        var enviada = await navegador.EnviarAsync($"/portal/depois/{minha}", ("Avaliacao.Nota", "9"), ("Avaliacao.Comentario", "Atendimento atencioso"), ("Avaliacao.Acao", "enviar"));
        (enviada.Situacao, enviada.Destino).Should().Be((HttpStatusCode.Redirect, $"/portal/depois/{minha}?enviada=1"), "gravou e redirecionou: F5 não reenvia");
        // Toque duplo: o mesmo envio de novo (mesmos campos da página aberta) recebe a página com a recusa, não um erro em branco.
        var dobrado = await navegador.EnviarAsync($"/portal/depois/{minha}", ("Avaliacao.Nota", "3"), ("Avaliacao.Comentario", "Segundo toque"), ("Avaliacao.Acao", "enviar"));
        dobrado.Situacao.Should().Be(HttpStatusCode.OK);
        dobrado.Html.Should().Contain("Você já respondeu sobre esta consulta").And.Contain("Você deu nota 9 a esta consulta").And.NotContain("Segundo toque");
        var volta = await navegador.AbrirAsync(enviada.Destino!);
        volta.Html.Should().Contain("Sua resposta foi enviada").And.NotContain("<form");

        using (var escopo = hospedeiro.Servicos.CreateScope())
        {
            var gravada = await escopo.ServiceProvider.GetRequiredService<BancoCdml>().Set<AvaliacaoDaConsulta>().SingleAsync();
            (gravada.AgendamentoId, gravada.Nota, gravada.Comentario).Should().Be((minha, (int?)9, "Atendimento atencioso"));
        }

        var deNovo = await navegador.AbrirAsync($"/portal/depois/{minha}");
        deNovo.Html.Should().Contain("Você deu nota 9 a esta consulta").And.NotContain("Atendimento atencioso", "a página não repete o comentário").And.NotContain("<form");

        // A consulta de outra paciente, pelo endereço: a mesma resposta da que não existe, e o envio não grava.
        var cruzada = await navegador.AbrirAsync($"/portal/depois/{deOutra}");
        cruzada.Html.Should().Contain("Consulta não encontrada").And.NotContain("Como foi a consulta?");
        (await navegador.AbrirAsync($"/portal/depois/{Guid.NewGuid()}")).Html.Should().Contain("Consulta não encontrada");
        await navegador.AbrirAsync($"/portal/depois/{minha}");
        // Sem a página da consulta não há formulário com esse nome: o envio forjado não é atendido; o que prova é o banco.
        var forjado = await navegador.EnviarAsync($"/portal/depois/{deOutra}", ("_handler", "portal-como-foi"), ("Avaliacao.Nota", "0"), ("Avaliacao.Acao", "enviar"));
        forjado.Situacao.Should().Be(HttpStatusCode.BadRequest, "não há formulário com esse nome na página da consulta que não é dela");
        forjado.Html.Should().NotContain("Obrigado").And.NotContain("Você deu nota");
        using (var escopo = hospedeiro.Servicos.CreateScope())
        {
            (await escopo.ServiceProvider.GetRequiredService<BancoCdml>().Set<AvaliacaoDaConsulta>().CountAsync()).Should().Be(1, "a consulta de outra paciente não recebe nota");
        }

        // Sem sessão, a página manda para a entrada.
        using var semSessao = hospedeiro.NovoNavegador();
        (await semSessao.AbrirAsync($"/portal/depois/{minha}")).Destino.Should().StartWith("/portal/entrar");
    }
}
