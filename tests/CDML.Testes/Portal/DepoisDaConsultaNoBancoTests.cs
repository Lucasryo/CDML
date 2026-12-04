using System.Text.Json;
using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Analise.Satisfacao;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portal.DepoisDaConsulta;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Acesso;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Portal;

/// <summary>
/// v111 sobre um PostgreSQL de verdade (dados fictícios; hoje é quinta, 12/11/2026): o "Depois da consulta" só com registros
/// administrativos e só do próprio paciente, "Como foi a consulta?" uma vez por consulta e até 7 dias, e a visão Satisfação só
/// para quem tem a permissão. O cenário é o do balcão: uma consulta particular de R$ 350,00 com a paciente presente.
/// </summary>
public class DepoisDaConsultaNoBancoTests
{
    private const string Evolucao = "EVOLUCAO-SIGILOSA paciente refere dor ha tres dias";
    private const string Queixa = "QUEIXA-SIGILOSA";
    private const string Orientacao = "ORIENTACAO-DO-RETORNO trazer exames";

    private sealed record Cena(AmbienteComBanco A, Guid Profissional, Guid Paciente, Guid Outro, Guid Consulta, DateOnly Dia, Guid Receita);

    private static readonly Autor Dra = new(null, "Dra. Exemplo Balcão");

    /// <summary>A consulta do cenário paga no balcão e atendida, com evolução escrita, uma receita e um retorno pedido em 30 dias.</summary>
    private static async Task<Cena> CenaAsync(bool paga = true)
    {
        var c = await BalcaoNoBancoTests.CenarioAsync();
        var a = c.A;
        var dia = a.Relogio.Hoje;
        if (paga)
        {
            var recebido = await a.Servico<IServicoDoBalcao>().ReceberAsync(BalcaoNoBancoTests.Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Dinheiro, 350m)));
            recebido.Sucesso.Should().BeTrue(recebido.Mensagem);
        }

        var banco = a.Banco();
        var agora = a.Relogio.Agora;
        var ag = await banco.Set<Agendamento>().SingleAsync(x => x.Id == c.Agendamento);
        var atendimento = AtendimentoClinico.Abrir(ag, dia, Dra, agora);
        atendimento.RegistrarEvolucao(Queixa, null, SinaisInformados.Nenhum, Evolucao, null, agora);
        var receita = Prescricao.Emitir(atendimento, ["Dipirona 500 mg, 1 comprimido se dor"], null, Dra, agora);
        banco.Add(atendimento);
        banco.Add(receita);
        banco.Add(RetornoDevido.Pedir(c.Paciente, c.Profissional, null, null, 30, Orientacao, ag.Id, dia, Dra, agora));
        ag.MarcarAtendido(Dra, agora);
        var outra = CDML.Dominio.Cadastros.Contraparte.Criar(CDML.Dominio.Cadastros.TipoDeContraparte.Paciente, "Outra Paciente Fictícia", null, agora);
        banco.Add(outra);
        await banco.SaveChangesAsync();
        return new Cena(a, c.Profissional, c.Paciente, outra.Id, c.Agendamento, dia, receita.Id);
    }

    /// <summary>Mais uma consulta realizada (direto no banco), para as contas da satisfação.</summary>
    private static async Task<Guid> RealizadaAsync(AmbienteComBanco a, Guid paciente, Guid profissional, DateOnly dia, TimeOnly inicio)
    {
        var banco = a.Banco();
        var agora = new DateTimeOffset(dia.ToDateTime(inicio), TimeSpan.FromHours(-3));
        var ag = Agendamento.Marcar(paciente, profissional, dia, inicio, 30, TipoDeAgendamento.Consulta, null, false, null, null, Dra, agora);
        ag.RegistrarChegada(dia, Dra, agora);
        ag.MarcarAtendido(Dra, agora);
        banco.Add(ag);
        await banco.SaveChangesAsync();
        return ag.Id;
    }

    [FatoComBanco]
    public async Task O_resumo_junta_documento_retorno_pagamento_e_proxima_consulta_sem_nada_do_prontuario()
    {
        var c = await CenaAsync();
        await using var a = c.A;
        var depois = a.Servico<IServicoDepoisDaConsulta>();

        var r = (await depois.ResumoAsync(c.Paciente, c.Consulta))!;

        (r.Data, r.Profissional, r.Tipo, r.SemItens).Should().Be((c.Dia, "Dra. Exemplo Balcão", "Consulta", false));
        r.Documentos.Should().ContainSingle(d => d.Tipo == "receita" && d.Id == c.Receita, "a mesma receita que a aba Documentos deixa abrir");
        r.Retorno.Should().NotBeNull();
        (r.Retorno!.Ate, r.Retorno.Com, r.Retorno.ProfissionalId, r.Retorno.MarcadoPara, r.Retorno.Vencido, r.Retorno.Origem)
            .Should().Be((c.Dia.AddDays(30 + RetornoDevido.FolgaDoPedido), "Dra. Exemplo Balcão", (Guid?)c.Profissional, (DateOnly?)null, false, OrigemDoRetorno.PedidoDoProfissional));
        r.Pagamentos.Should().ContainSingle().Which.Valor.Should().Be(350m);
        (await a.Servico<CDML.Aplicacao.Portal.IServicoDoPortalDoPaciente>().DocumentoAsync(c.Paciente, "recibo", r.Pagamentos[0].ReciboId)).Should().NotBeNull("o recibo abre pela rota de documentos que já existe");
        r.FaltaPagar.Should().Be(0m);
        r.Proxima.Should().BeNull();
        r.Pergunta.Should().Be(new PerguntaDaConsulta(true, c.Dia.AddDays(7), false, null));

        // Nada do prontuário sai no resumo: nem a evolução, nem a queixa, nem a orientação que o profissional escreveu no retorno.
        var tudo = JsonSerializer.Serialize(r);
        tudo.Should().NotContain("SIGILOSA").And.NotContain("ORIENTACAO-DO-RETORNO").And.NotContain("Dipirona", "o conteúdo da receita só abre no documento");

        // Com o retorno marcado, a página mostra o horário em vez do pedido; e ele é a próxima consulta.
        var volta = c.Dia.AddDays(28);
        var banco = a.Banco();
        banco.Add(Agendamento.Marcar(c.Paciente, c.Profissional, volta, new TimeOnly(9, 0), 30, TipoDeAgendamento.Retorno, null, false, null, null, Dra, a.Relogio.Agora));
        await banco.SaveChangesAsync();
        var comVolta = (await depois.ResumoAsync(c.Paciente, c.Consulta))!;
        comVolta.Retorno!.MarcadoPara.Should().Be(volta);
        (comVolta.Proxima!.Data, comVolta.Proxima.Tipo).Should().Be((volta, "Retorno"));
    }

    [FatoComBanco]
    public async Task Consulta_nao_paga_mostra_o_que_falta_e_retorno_fora_do_prazo_fica_vencido()
    {
        var c = await CenaAsync(paga: false);
        await using var a = c.A;
        var depois = a.Servico<IServicoDepoisDaConsulta>();

        var r = (await depois.ResumoAsync(c.Paciente, c.Consulta))!;
        r.Pagamentos.Should().BeEmpty();
        r.FaltaPagar.Should().Be(350m, "a conta prevista da consulta segue em aberto");

        a.Relogio.Hoje = c.Dia.AddDays(60);
        var tarde = (await depois.ResumoAsync(c.Paciente, c.Consulta))!;
        (tarde.Retorno!.Vencido, tarde.Retorno.DiaParaPedir).Should().Be((true, c.Dia.AddDays(60)));
        tarde.Pergunta.Should().BeNull("passados os 7 dias sem resposta, a pergunta some");
    }

    [FatoComBanco]
    public async Task Paciente_nao_abre_nem_avalia_a_consulta_de_outro_e_consulta_nao_realizada_nao_tem_pagina()
    {
        var c = await CenaAsync();
        await using var a = c.A;
        var depois = a.Servico<IServicoDepoisDaConsulta>();

        (await depois.ResumoAsync(c.Outro, c.Consulta)).Should().BeNull("acesso cruzado: a consulta é de outra paciente");
        var cruzada = await depois.ResponderAsync(c.Outro, c.Consulta, 0, "não sou eu");
        (cruzada.Sucesso, cruzada.Motivo, cruzada.Mensagem).Should().Be((false, (MotivoDaFalha?)MotivoDaFalha.NaoEncontrado, ServicoDepoisDaConsulta.FraseNaoEncontrada));
        (await depois.ResumoAsync(c.Paciente, Guid.NewGuid())).Should().BeNull("a que não existe responde igual");
        (await a.Banco().Set<AvaliacaoDaConsulta>().CountAsync()).Should().Be(0, "nada foi gravado pela tentativa cruzada");

        // A consulta marcada (não realizada) do próprio paciente não tem "depois" nem aceita nota.
        var banco = a.Banco();
        var marcada = Agendamento.Marcar(c.Paciente, c.Profissional, c.Dia.AddDays(1), new TimeOnly(9, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, Dra, a.Relogio.Agora);
        banco.Add(marcada);
        await banco.SaveChangesAsync();
        (await depois.ResumoAsync(c.Paciente, marcada.Id)).Should().BeNull();
        (await depois.ResponderAsync(c.Paciente, marcada.Id, 10, null)).Sucesso.Should().BeFalse();

        // E a dona da consulta abre e avalia.
        (await depois.ResumoAsync(c.Paciente, c.Consulta)).Should().NotBeNull();
        (await depois.ResponderAsync(c.Paciente, c.Consulta, 10, null)).Sucesso.Should().BeTrue();
    }

    [FatoComBanco]
    public async Task Uma_resposta_por_consulta_ate_sete_dias_e_pular_tambem_encerra_a_pergunta()
    {
        var c = await CenaAsync();
        await using var a = c.A;
        var depois = a.Servico<IServicoDepoisDaConsulta>();
        var segunda = await RealizadaAsync(a, c.Paciente, c.Profissional, c.Dia, new TimeOnly(14, 0));
        var terceira = await RealizadaAsync(a, c.Paciente, c.Profissional, c.Dia, new TimeOnly(15, 0));

        (await depois.ResponderAsync(c.Paciente, c.Consulta, 11, null)).Campo.Should().Be("nota");
        (await depois.ResponderAsync(c.Paciente, c.Consulta, 9, new string('a', AvaliacaoDaConsulta.ComentarioMaximo + 1))).Campo.Should().Be("comentario");
        var primeira = await depois.ResponderAsync(c.Paciente, c.Consulta, 9, "  Atendimento   atencioso ");
        primeira.Sucesso.Should().BeTrue(primeira.Mensagem);
        var repetida = await depois.ResponderAsync(c.Paciente, c.Consulta, 2, "mudei de ideia");
        (repetida.Sucesso, repetida.Mensagem).Should().Be((false, ServicoDepoisDaConsulta.FraseJaRespondida));
        var gravada = await a.Banco().Set<AvaliacaoDaConsulta>().SingleAsync(x => x.AgendamentoId == c.Consulta);
        (gravada.Nota, gravada.Comentario, gravada.PacienteId, gravada.ProfissionalId, gravada.DataDaConsulta)
            .Should().Be(((int?)9, "Atendimento atencioso", c.Paciente, c.Profissional, c.Dia));
        (await depois.ResumoAsync(c.Paciente, c.Consulta))!.Pergunta.Should().Be(new PerguntaDaConsulta(false, c.Dia.AddDays(7), true, 9));

        // O banco também guarda a regra: segunda linha para o mesmo agendamento não entra (índice único).
        var direto = a.Banco();
        direto.Add(AvaliacaoDaConsulta.Responder(await direto.Set<Agendamento>().SingleAsync(x => x.Id == c.Consulta), 5, null, c.Dia, a.Relogio.Agora));
        var ato = () => direto.SaveChangesAsync();
        await ato.Should().ThrowAsync<DbUpdateException>();

        // Pular grava sem nota e a pergunta não volta.
        (await depois.ResponderAsync(c.Paciente, segunda, null, "não vai")).Sucesso.Should().BeTrue();
        var pulo = await a.Banco().Set<AvaliacaoDaConsulta>().SingleAsync(x => x.AgendamentoId == segunda);
        (pulo.Nota, pulo.Comentario).Should().Be(((int?)null, (string?)null));
        (await depois.ResumoAsync(c.Paciente, segunda))!.Pergunta.Should().Be(new PerguntaDaConsulta(false, c.Dia.AddDays(7), true, null));
        (await depois.ResponderAsync(c.Paciente, segunda, 10, null)).Mensagem.Should().Be(ServicoDepoisDaConsulta.FraseJaRespondida);

        // O prazo: no sétimo dia ainda vale; no oitavo, não.
        a.Relogio.Hoje = c.Dia.AddDays(8);
        (await depois.ResponderAsync(c.Paciente, terceira, 10, null)).Campo.Should().Be("prazo");
        (await depois.ResumoAsync(c.Paciente, terceira))!.Pergunta.Should().BeNull();
        a.Relogio.Hoje = c.Dia.AddDays(7);
        (await depois.ResumoAsync(c.Paciente, terceira))!.Pergunta!.PodeResponder.Should().BeTrue();
        (await depois.ResponderAsync(c.Paciente, terceira, 10, null)).Sucesso.Should().BeTrue();
        (await a.Banco().Set<AvaliacaoDaConsulta>().CountAsync()).Should().Be(3);
    }

    [FatoComBanco]
    public async Task Com_o_recurso_desligado_a_pergunta_some_e_com_o_depois_desligado_a_pagina_tambem()
    {
        var c = await CenaAsync();
        await using var a = c.A;
        var depois = a.Servico<IServicoDepoisDaConsulta>();
        a.Usuario.Entrar("Dona Exemplo", [PermissoesDoAcesso.ConfigurarRecursos]);
        var admin = a.Servico<IAdministracaoDeRecursos>();

        (await admin.MudarAsync(new MudancaPedida(RecursosDoPortalDepois.ComoFoiAConsulta, EscopoDoRecurso.Ambiente, "Production", false, null))).Sucesso.Should().BeTrue();
        var semPergunta = (await depois.ResumoAsync(c.Paciente, c.Consulta))!;
        semPergunta.Pergunta.Should().BeNull();
        semPergunta.Documentos.Should().ContainSingle("o resto da página continua");
        (await depois.ResponderAsync(c.Paciente, c.Consulta, 10, null)).Mensagem.Should().Be(ServicoDepoisDaConsulta.FraseDesligada);

        (await admin.MudarAsync(new MudancaPedida(RecursosDoPortalDepois.DepoisDaConsulta, EscopoDoRecurso.Ambiente, "Production", false, null))).Sucesso.Should().BeTrue();
        (await depois.LigadoAsync()).Should().BeFalse();
        (await depois.ResumoAsync(c.Paciente, c.Consulta)).Should().BeNull();
        (await a.Banco().Set<AvaliacaoDaConsulta>().CountAsync()).Should().Be(0);
    }

    [FatoComBanco]
    public async Task A_satisfacao_e_so_de_quem_tem_a_permissao_e_a_conta_bate_com_as_notas()
    {
        var c = await CenaAsync();
        await using var a = c.A;
        var depois = a.Servico<IServicoDepoisDaConsulta>();
        // Dez notas no dia do cenário (6 promotores, 2 neutros, 2 detratores → NPS +40) e um pulo.
        (int Nota, string? Comentario)[] notas =
        [
            (10, "Recepção atenciosa"), (10, null), (9, "A recepção foi rápida"), (9, null), (9, null), (9, null), (8, "Espera longa"), (7, null),
            (6, "A espera na recepção cansou"), (0, "Esperei demais, espera sem aviso"),
        ];
        (await depois.ResponderAsync(c.Paciente, c.Consulta, notas[0].Nota, notas[0].Comentario)).Sucesso.Should().BeTrue();
        for (var i = 1; i < notas.Length; i++)
        {
            a.Relogio.Hora = new TimeOnly(10, i);
            var id = await RealizadaAsync(a, i % 2 == 0 ? c.Paciente : c.Outro, c.Profissional, c.Dia, new TimeOnly(17, 0).AddMinutes(30 * i));
            (await depois.ResponderAsync(i % 2 == 0 ? c.Paciente : c.Outro, id, notas[i].Nota, notas[i].Comentario)).Sucesso.Should().BeTrue();
        }

        var pulada = await RealizadaAsync(a, c.Outro, c.Profissional, c.Dia, new TimeOnly(22, 30));
        (await depois.ResponderAsync(c.Outro, pulada, null, null)).Sucesso.Should().BeTrue();
        var satisfacao = a.Servico<IServicoDaSatisfacao>();

        // Recepção, profissional e financeiro não leem: nem o número, nem quem escreveu.
        a.Usuario.Entrar("Dra. Exemplo Balcão", [CDML.Aplicacao.Consultorio.PermissoesDoConsultorio.Atender, PermissoesDaRecepcao.Ver, PermissoesDoFinanceiro.Ver]);
        var negado = await satisfacao.LerAsync(c.Dia.AddDays(-30), c.Dia);
        (negado.Sucesso, negado.Motivo, negado.Valor, negado.Mensagem).Should().Be((false, (MotivoDaFalha?)MotivoDaFalha.SemPermissao, (PainelDaSatisfacao?)null, ServicoDaSatisfacao.FraseSemPermissao));

        a.Usuario.Entrar("Gerente Exemplo", [PermissoesDaSatisfacao.Ver]);
        var lido = await satisfacao.LerAsync(c.Dia.AddDays(-30), c.Dia);
        lido.Sucesso.Should().BeTrue(lido.Mensagem);
        var p = lido.Valor!;
        (p.Conta.Promotores, p.Conta.Neutros, p.Conta.Detratores, p.Conta.Respostas, p.Conta.Nps, p.Pulos).Should().Be((6, 2, 2, 10, (int?)40, 1));
        p.PorMes.Should().ContainSingle().Which.Should().Be(new NpsDoMes(c.Dia.Year, c.Dia.Month, p.Conta));
        p.PorProfissional.Should().ContainSingle().Which.Should().Be(new NpsDoProfissional(c.Profissional, "Dra. Exemplo Balcão", p.Conta));
        p.TotalDeComentarios.Should().Be(5);
        p.Comentarios.Select(x => x.Nota).Should().Equal([0, 6, 8, 9, 10], "os de nota baixa primeiro; depois, do mais recente ao mais antigo");
        p.Comentarios[0].Paciente.Should().Be("Outra Paciente Fictícia", "a gerência vê quem escreveu, para abrir a ficha");
        p.Comentarios[0].PacienteId.Should().Be(c.Outro);
        p.Comentarios[^1].Paciente.Should().Be("Paciente Exemplo Balcão");
        p.Termos.Should().Equal(new TermoCitado("espera", 3), new TermoCitado("recepcao", 3));

        // Fora do período não entra; período invertido ou longo demais é recusado.
        (await satisfacao.LerAsync(c.Dia.AddDays(1), c.Dia.AddDays(30))).Valor!.Conta.Respostas.Should().Be(0);
        (await satisfacao.LerAsync(c.Dia, c.Dia.AddDays(-1))).Campo.Should().Be("ate");
        (await satisfacao.LerAsync(c.Dia.AddDays(-800), c.Dia)).Campo.Should().Be("de");

        // Recurso desligado pela clínica: nem a gerência lê pelo serviço (a rota já mostra "recurso desligado").
        a.Usuario.Entrar("Dona Exemplo", [PermissoesDoAcesso.ConfigurarRecursos, PermissoesDaSatisfacao.Ver]);
        (await a.Servico<IAdministracaoDeRecursos>().MudarAsync(new MudancaPedida(RecursosDoPortalDepois.Satisfacao, EscopoDoRecurso.Ambiente, "Production", false, null))).Sucesso.Should().BeTrue();
        var desligado = await satisfacao.LerAsync(c.Dia.AddDays(-30), c.Dia);
        (desligado.Sucesso, desligado.Valor, desligado.Mensagem).Should().Be((false, (PainelDaSatisfacao?)null, ServicoDaSatisfacao.FraseDesligada));
    }

    [Fact]
    public void A_permissao_da_satisfacao_nasce_com_o_gerente_e_nao_com_profissional_recepcao_financeiro_nem_enfermagem()
    {
        var catalogo = new CatalogoDePermissoes(CatalogoDePermissoes.AssembliesDoSistema());
        catalogo.Existe(PermissoesDaSatisfacao.Ver).Should().BeTrue("a permissão é declarada com [Permissao] e o catálogo a acha sozinho");
        ClassificacaoDasPermissoes.EhAdministracao(PermissoesDaSatisfacao.Ver).Should().BeFalse();
        PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Gerente, catalogo).Should().Contain(PermissoesDaSatisfacao.Ver);
        foreach (var perfil in new[] { PerfilDePartida.Profissional, PerfilDePartida.Recepcao, PerfilDePartida.Financeiro, PerfilDePartida.Enfermagem, PerfilDePartida.PainelDeChamada })
        {
            PerfisDoSistema.PermissoesDePartida(perfil, catalogo).Should().NotContain(PermissoesDaSatisfacao.Ver, $"{perfil} não vê quem escreveu");
        }
    }
}
