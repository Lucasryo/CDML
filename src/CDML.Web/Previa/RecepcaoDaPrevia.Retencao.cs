using CDML.Aplicacao.Recepcao.Retencao;
using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using Contraparte = CDML.Dominio.Cadastros.Contraparte;

namespace CDML.Web.Previa;

/// <summary>
/// A retenção na prévia: três regras vigentes ("sem voltar há 1 ano", "eletrocardiograma anual" a partir dos 40 anos e "clínica geral
/// particular sem voltar há 6 meses") e uma encerrada, com pacientes fictícios em todos os estados — para convidar (com aceite, sem
/// aceite, sem celular), convidado (entregue, lido), quer agendar (com o pedido aberto no Pré-atendimento), agora não, recusado pela
/// Meta, contato por telefone — e os que ficam fora (pediu para não receber, falecimento, horário marcado, dispensado, sem data de
/// nascimento). Convites de semanas atrás alimentam o resultado (dois agendaram depois, um pediu para parar). O envio simula ligado
/// (a clínica real nasce desligada); o preço é fictício. Telefones com DDD 99. O motor é o de verdade.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    public IRetencaoNaTela Retencao(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new RetencaoSobreOMotor(new ServicoDaRetencao(dados, usuario, relogio, _calendario, new WhatsAppDaPrevia.EnvioDaPrevia()));
    }

    private static void SemearRetencao(DadosEmMemoria d, DateOnly hoje, DateTimeOffset agora)
    {
        var joana = new Autor(null, "Joana Matos");
        var gerente = new Autor(UsuarioDaPrevia.IdFixo, "Dra. Lívia Moraes");
        var profissionais = d.Ler<ProfissionalDaClinica>().ToDictionary(p => p.Nome);
        var livia = profissionais["Dra. Lívia Moraes"];
        var teresa = profissionais["Dra. Teresa Aguiar"];
        var caio = profissionais["Dr. Caio Bittencourt"];
        var tipos = d.Ler<TipoDeAtendimentoDaAgenda>().ToDictionary(t => t.Nome);
        var consulta = tipos["Consulta"];
        var eletro = tipos["Eletrocardiograma"];
        var aurora = d.Ler<ConvenioDeFaturamento>().First(c => d.Ler<Contraparte>().Any(p => p.Id == c.ContraparteId && p.Nome == "Aurora Saúde")).Id;
        DateTimeOffset Em(DateOnly dia, int h, int m = 0) => new(dia.ToDateTime(new TimeOnly(h, m)), Fuso);

        // A configuração: convites ligados pela direção (simulado), com um preço fictício por mensagem de marketing.
        var config = d.Por(ConfiguracaoDaRetencao.Padrao());
        config.Definir(true, 0.35m, gerente, agora.AddDays(-20));

        // As regras.
        RegraDeRetencao Regra(DadosDaRegraDeRetencao dados) => d.Por(RegraDeRetencao.Criar(dados, gerente, agora.AddDays(-40)));
        var umAno = Regra(new DadosDaRegraDeRetencao("Sem voltar há 1 ano", TipoDaRegraDeRetencao.SemVoltar, 365, null, null, null, null, null, PagamentoNaRetencao.Qualquer,
            null, ModeloDaRetencao.ConviteDeRetorno, 90, 30, hoje.AddDays(-60), null));
        var ecg = Regra(new DadosDaRegraDeRetencao("Eletrocardiograma anual (40+)", TipoDaRegraDeRetencao.SemTipoDeAtendimento, 330, null, null, eletro.Id, 40, null,
            PagamentoNaRetencao.Qualquer, null, ModeloDaRetencao.LembreteDeCuidado, 60, 30, hoje.AddDays(-60), null));
        var cardio = Regra(new DadosDaRegraDeRetencao("Clínica geral particular: 6 meses", TipoDaRegraDeRetencao.SemVoltar, 180, null, "Clínica geral", null, null, null,
            PagamentoNaRetencao.Particular, null, ModeloDaRetencao.ConviteDeRetorno, 45, 21, hoje.AddDays(-60), null));
        var inverno = Regra(new DadosDaRegraDeRetencao("Campanha de inverno", TipoDaRegraDeRetencao.SemVoltar, 120, null, null, null, 60, null, PagamentoNaRetencao.Qualquer,
            null, ModeloDaRetencao.LembreteDeCuidado, 60, 30, hoje.AddDays(-150), hoje.AddDays(-90)));
        inverno.Desativar(gerente, agora.AddDays(-89));

        // Pacientes só desta parte (telefones com DDD 99; nomes e CPFs inventados).
        var n = 40;
        Guid Pessoa(string nome, int? ano, string? celular, bool consente, bool aceita)
        {
            n++;
            var c = Contraparte.Criar(TipoDeContraparte.Paciente, nome, Cpf($"5{n:D2}417{n:D2}3"[..9]), agora);
            c.DefinirContato(null, celular, null);
            if (consente) c.DefinirConsentimento(ConsentimentoDeComunicacao.Registrar(false, true, false, "Ficha assinada na recepção", joana, agora.AddDays(-200)));
            d.Por(c);
            d.Por(CDML.Dominio.Recepcao.Paciente.Criar(c, new FichaInformada(null, ano is { } a ? new DateOnly(a, 1 + (n % 12), 1 + (n % 27)) : null, SexoDoPaciente.NaoInformado,
                null, null, null, null, null, null), hoje, joana, agora));
            if (aceita)
            {
                var p = d.Por(PreferenciaDeRetencao.Nova(c.Id));
                p.RegistrarAceite(true, "Ficha assinada na recepção (convites)", joana, agora.AddDays(-200));
            }

            return c.Id;
        }

        string Cel(int i) => $"(99) 97{i:D3}-{4000 + i:D4}";

        Agendamento Atendido(Guid paciente, ProfissionalDaClinica p, DateOnly dia, TipoDeAtendimentoDaAgenda tipo, Guid? convenio)
        {
            var a = d.Por(Agendamento.Marcar(paciente, p.Id, dia, new TimeOnly(9, 0), tipo.DuracaoEmMinutos, tipo.Natureza, convenio, false, null, null, joana,
                Em(dia.AddDays(-10), 10), tipo.Id));
            a.RegistrarChegada(dia, joana, Em(dia, 8, 50));
            a.MarcarAtendido(joana, Em(dia, 9, 30));
            return a;
        }

        // Para convidar: com aceite (podem receber).
        var amelia = Pessoa("Amélia Torres Vianna", 1968, Cel(1), true, true);
        Atendido(amelia, livia, hoje.AddDays(-410), consulta, null);
        Atendido(amelia, caio, hoje.AddDays(-400), eletro, null);
        var breno = Pessoa("Breno Cavalcanti Lopes", 1979, Cel(2), true, true);
        Atendido(breno, teresa, hoje.AddDays(-520), consulta, aurora);
        var celia = Pessoa("Célia Moura Paixão", 1955, Cel(3), true, true);
        Atendido(celia, livia, hoje.AddDays(-372), consulta, null);
        Atendido(celia, livia, hoje.AddDays(-372), eletro, null);
        var dario = Pessoa("Dário Fontana Reis", 1983, Cel(4), true, true);
        Atendido(dario, livia, hoje.AddDays(-250), consulta, null);
        var eunice = Pessoa("Eunice Batista Prado", 1949, Cel(5), true, true);
        Atendido(eunice, teresa, hoje.AddDays(-700), consulta, null);

        // Para convidar, mas não pelo WhatsApp: consentiu a confirmação e não o convite; sem celular (só fixo); sem consentimento.
        var fabio = Pessoa("Fábio Guimarães Rocha", 1972, Cel(6), true, false);
        Atendido(fabio, livia, hoje.AddDays(-430), consulta, null);
        var gilda = Pessoa("Gilda Assunção Melo", 1951, "(99) 3300-0107", true, true);
        Atendido(gilda, teresa, hoje.AddDays(-390), consulta, null);
        Atendido(gilda, caio, hoje.AddDays(-388), eletro, null);
        var heitor = Pessoa("Heitor Nascimento Brito", 1990, Cel(8), false, false);
        Atendido(heitor, livia, hoje.AddDays(-600), consulta, null);

        // Convidados (dentro do intervalo), com a mensagem em estados diferentes, e as respostas.
        var n2 = 0;
        (ConviteDeRetencao Convite, MensagemDeWhatsApp Mensagem) Convidar(Guid paciente, RegraDeRetencao regra, DateTimeOffset quando)
        {
            n2++;
            var tel = TelefoneCelular.Normalizar(d.Ler<Contraparte>().First(c => c.Id == paciente).Telefone) ?? "5599970000000";
            var m = d.Por(MensagemDeWhatsApp.Preparar(FinalidadeDaMensagem.ConviteDeRetencao, RegrasDaRetencao.Chave(regra.Id, paciente, DiaEmBrasilia.De(quando)),
                ModelosDoWhatsApp.De(regra.Modelo).NomePadrao, tel, null, paciente, null, null, null, null, joana, quando));
            m.RegistrarAceite($"wamid.PREVIA-ret{n2}", quando);
            var c = d.Por(ConviteDeRetencao.PeloWhatsApp(regra.Id, paciente, m.Id, joana, quando));
            return (c, m);
        }

        var iara = Pessoa("Iara Cordeiro Lemos", 1977, Cel(9), true, true);
        Atendido(iara, livia, hoje.AddDays(-480), consulta, null);
        Convidar(iara, umAno, agora.AddDays(-3)).Mensagem.AplicarStatus("delivered", agora.AddDays(-3).AddMinutes(1), null, null);

        var jonas = Pessoa("Jonas Ribeiro Falcão", 1962, Cel(10), true, true);
        Atendido(jonas, teresa, hoje.AddDays(-450), consulta, null);
        Convidar(jonas, umAno, agora.AddDays(-5)).Mensagem.AplicarStatus("read", agora.AddDays(-5).AddHours(2), null, null);

        var kelly = Pessoa("Kelly Andrade Siqueira", 1986, Cel(11), true, true);
        Atendido(kelly, livia, hoje.AddDays(-390), consulta, null);
        var (ck, mk) = Convidar(kelly, umAno, agora.AddDays(-2));
        mk.AplicarStatus("read", agora.AddDays(-2).AddMinutes(20), null, null);
        mk.RegistrarResposta(RespostaDoPaciente.QuerAgendar, agora.AddDays(-2).AddMinutes(22));
        ck.RegistrarResposta(RespostaAoConvite.QuerAgendar, agora.AddDays(-2).AddMinutes(22));
        d.Por(MensagemRecebidaDoWhatsApp.Registrar("wamid.PREVIA-retr1", TelefoneCelular.Normalizar(Cel(11))!, TipoDaMensagemRecebida.Botao, ModelosDoWhatsApp.BotaoQueroAgendar,
            agora.AddDays(-2).AddMinutes(22), mk, null, RespostaDoPaciente.QuerAgendar, $"Quer agendar (convite \"{umAno.Nome}\"): ligue para o paciente e marque o horário.", true));

        var lauro = Pessoa("Lauro Pacheco Dutra", 1958, Cel(12), true, true);
        Atendido(lauro, livia, hoje.AddDays(-500), consulta, null);
        var (cl, ml) = Convidar(lauro, umAno, agora.AddDays(-8));
        ml.RegistrarResposta(RespostaDoPaciente.AgoraNao, agora.AddDays(-8).AddHours(1));
        cl.RegistrarResposta(RespostaAoConvite.AgoraNao, agora.AddDays(-8).AddHours(1));

        var mirela = Pessoa("Mirela Santana Coutinho", 1981, Cel(13), true, true);
        Atendido(mirela, teresa, hoje.AddDays(-395), consulta, null);
        var (_, mm) = Convidar(mirela, umAno, agora.AddDays(-1));
        mm.AplicarStatus("failed", agora.AddDays(-1).AddMinutes(1), null, "código 131026: o número não recebe WhatsApp (não tem conta ou não aceitou os termos).");

        var nelson = Pessoa("Nelson Teixeira Amaral", 1970, Cel(14), true, false);
        Atendido(nelson, livia, hoje.AddDays(-620), consulta, null);
        d.Por(ConviteDeRetencao.PorContato(umAno.Id, nelson, MeioDoConvite.Telefone, "Não atendeu; deixei recado na caixa postal.", RespostaAoConvite.Nenhuma, joana,
            agora.AddDays(-4)));

        // Fora da lista: pediu para não receber, falecimento, já tem horário, dispensado, sem data de nascimento (regra com idade).
        var otilia = Pessoa("Otília Brandão Neves", 1953, Cel(15), true, false);
        Atendido(otilia, livia, hoje.AddDays(-460), consulta, null);
        d.Por(PreferenciaDeRetencao.Nova(otilia)).NaoReceberMais(MotivoDeNaoReceber.PediuPeloWhatsApp, null, new Autor(null, "Paciente, por WhatsApp"), agora.AddDays(-30));
        var paulo = Pessoa("Paulo Henrique Viana", 1940, null, false, false);
        Atendido(paulo, teresa, hoje.AddDays(-540), consulta, null);
        d.Por(PreferenciaDeRetencao.Nova(paulo)).NaoReceberMais(MotivoDeNaoReceber.Faleceu, "A família avisou por telefone.", joana, agora.AddDays(-15));
        var quiteria = Pessoa("Quitéria Lins Sobral", 1966, Cel(17), true, true);
        Atendido(quiteria, livia, hoje.AddDays(-420), consulta, null);
        d.Por(Agendamento.Marcar(quiteria, livia.Id, hoje.AddDays(9), new TimeOnly(15, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, joana, agora.AddDays(-1),
            consulta.Id));
        var renan = Pessoa("Renan Quadros Peixoto", 1975, Cel(18), true, true);
        Atendido(renan, teresa, hoje.AddDays(-640), consulta, null);
        d.Por(DispensaDaRetencao.Registrar(umAno.Id, renan, "Mudou de cidade; continua com médico de lá.", null, hoje, joana, agora.AddDays(-12)));
        var sofia = Pessoa("Sofia Barreto Campos", null, Cel(19), true, true);
        Atendido(sofia, caio, hoje.AddDays(-345), eletro, null);

        // O resultado: convites de semanas atrás. Dois agendaram depois (e já vieram), um pediu para parar, os outros não responderam.
        void Antigo(string nome, int ano, int diasDoConvite, RespostaAoConvite resposta, bool agendou, int i)
        {
            var p = Pessoa(nome, ano, Cel(i), true, resposta != RespostaAoConvite.PararDeReceber);
            Atendido(p, livia, hoje.AddDays(-diasDoConvite - 400), consulta, null);
            var quando = agora.AddDays(-diasDoConvite);
            var (c, m) = Convidar(p, umAno, quando);
            m.AplicarStatus("read", quando.AddHours(3), null, null);
            if (resposta != RespostaAoConvite.Nenhuma)
            {
                m.RegistrarResposta(resposta switch
                {
                    RespostaAoConvite.QuerAgendar => RespostaDoPaciente.QuerAgendar,
                    RespostaAoConvite.AgoraNao => RespostaDoPaciente.AgoraNao,
                    _ => RespostaDoPaciente.PararDeReceber,
                }, quando.AddHours(4));
                c.RegistrarResposta(resposta, quando.AddHours(4));
            }

            if (resposta == RespostaAoConvite.PararDeReceber)
            {
                d.Por(PreferenciaDeRetencao.Nova(p)).NaoReceberMais(MotivoDeNaoReceber.PediuPeloWhatsApp, null, new Autor(null, "Paciente, por WhatsApp"), quando.AddHours(4));
            }

            if (agendou)
            {
                var dia = hoje.AddDays(-diasDoConvite + 12);
                var a = d.Por(Agendamento.Marcar(p, livia.Id, dia, new TimeOnly(11, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, joana, quando.AddDays(1), consulta.Id));
                a.RegistrarChegada(dia, joana, Em(dia, 10, 50));
                a.MarcarAtendido(joana, Em(dia, 11, 30));
            }
        }

        Antigo("Tânia Moreira Lacerda", 1964, 50, RespostaAoConvite.QuerAgendar, true, 21);
        Antigo("Ubirajara Costa Leal", 1959, 48, RespostaAoConvite.Nenhuma, true, 22);
        Antigo("Vânia Rezende Tavares", 1973, 46, RespostaAoConvite.PararDeReceber, false, 23);
        Antigo("Wagner Pires Monteiro", 1980, 44, RespostaAoConvite.AgoraNao, false, 24);
        Antigo("Yara Fagundes Leite", 1967, 42, RespostaAoConvite.Nenhuma, false, 25);
    }
}
