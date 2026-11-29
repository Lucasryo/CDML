using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// As regras de recados, retornos devidos e documentos para entregar, sem banco (dados fictícios). Hoje é quinta, 12/11/2026,
/// 10h em Brasília.
/// </summary>
public class RegrasDasPendenciasTests
{
    private static readonly TimeSpan Brasilia = TimeSpan.FromHours(-3);
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, Brasilia);
    private static readonly Autor Joana = new(Guid.NewGuid(), "Joana Recepção");
    private static readonly Guid Profissional = Guid.NewGuid();

    private static DadosDoRecado Dados(Guid? paciente = null, string? deQuem = "Ana Exemplo", string? telefone = "(00) 90000-0001", string? assunto = "Quer remarcar",
        bool saude = false, DestinoDoRecado destino = DestinoDoRecado.Profissional, Guid? profissional = null, UrgenciaDoRecado urgencia = UrgenciaDoRecado.Normal,
        DateTimeOffset? prazo = null) =>
        new(paciente, deQuem, telefone, assunto, null, saude, destino, destino == DestinoDoRecado.Profissional ? profissional ?? Profissional : profissional, urgencia, prazo);

    [Fact]
    public void Recado_sem_cadastro_pede_quem_ligou_e_telefone_e_o_de_saude_so_vai_para_o_profissional()
    {
        Action semQuem = () => Recado.Anotar(Dados(deQuem: null), Joana, Agora);
        semQuem.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("deQuem");
        Action semTelefone = () => Recado.Anotar(Dados(telefone: null), Joana, Agora);
        semTelefone.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("telefone");
        Action telefoneCurto = () => Recado.Anotar(Dados(telefone: "1234"), Joana, Agora);
        telefoneCurto.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("telefone");
        Action semAssunto = () => Recado.Anotar(Dados(assunto: "  "), Joana, Agora);
        semAssunto.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("assunto");
        Action saudeParaOFaturamento = () => Recado.Anotar(Dados(saude: true, destino: DestinoDoRecado.Faturamento), Joana, Agora);
        saudeParaOFaturamento.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("destino");
        Action semProfissional = () => Recado.Anotar(Dados() with { ProfissionalId = null }, Joana, Agora);
        semProfissional.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("profissional");
        Action prazoPassado = () => Recado.Anotar(Dados(prazo: Agora.AddHours(-1)), Joana, Agora);
        prazoPassado.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("prazo");

        // B39: tudo o que falta vem de uma vez, cada campo com a sua frase.
        Action tudoErrado = () => Recado.Anotar(Dados(deQuem: null, telefone: null, assunto: " ") with { ProfissionalId = null }, Joana, Agora);
        tudoErrado.Should().Throw<RegrasVioladasException>().Which.Erros.Select(e => e.Campo).Should().Contain(["deQuem", "telefone", "assunto", "profissional"]);

        var doPaciente = Recado.Anotar(Dados(paciente: Guid.NewGuid(), deQuem: null, telefone: null), Joana, Agora);
        doPaciente.DeQuem.Should().BeNull("o paciente cadastrado já diz quem é e o telefone vem do cadastro");
        doPaciente.Situacao.Should().Be(SituacaoDoRecado.Aberto);
        doPaciente.AnotadoPorId.Should().Be(Joana.Id);
    }

    [Fact]
    public void Prazo_sugerido_urgente_em_duas_horas_normal_ate_as_18h_do_proximo_dia_util()
    {
        RegrasDosRecados.PrazoSugerido(UrgenciaDoRecado.Urgente, Agora).Should().Be(Agora.AddHours(2));
        RegrasDosRecados.PrazoSugerido(UrgenciaDoRecado.Normal, Agora).Should().Be(new DateTimeOffset(2026, 11, 13, 18, 0, 0, Brasilia));
        var sexta = new DateTimeOffset(2026, 11, 13, 16, 0, 0, Brasilia);
        RegrasDosRecados.PrazoSugerido(UrgenciaDoRecado.Normal, sexta).Should().Be(new DateTimeOffset(2026, 11, 16, 18, 0, 0, Brasilia), "na sexta, o próximo dia útil é segunda");
        Recado.Anotar(Dados(), Joana, Agora).Prazo.Should().Be(new DateTimeOffset(2026, 11, 13, 18, 0, 0, Brasilia), "sem prazo informado, vale o sugerido");
    }

    [Fact]
    public void Recado_respondido_volta_para_a_recepcao_e_o_retorno_em_que_falou_resolve()
    {
        var r = Recado.Anotar(Dados(prazo: Agora.AddHours(1)), Joana, Agora);
        RegrasDosRecados.Atrasado(r, Agora).Should().BeFalse();
        RegrasDosRecados.Atrasado(r, Agora.AddHours(2)).Should().BeTrue();

        Action semResposta = () => r.Responder(" ", new Autor(Guid.NewGuid(), "Dra. Exemplo"), Agora);
        semResposta.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("resposta");
        var resposta = r.Responder("Pode vir na terça às 8h.", new Autor(Guid.NewGuid(), "Dra. Exemplo"), Agora.AddMinutes(30));
        (r.Situacao, resposta.Tipo, resposta.RecadoId).Should().Be((SituacaoDoRecado.Respondido, TipoDeAndamentoDoRecado.Resposta, r.Id));

        var naoAtendeu = r.RegistrarRetorno(MeioDeContato.Telefone, false, null, Joana, Agora.AddMinutes(40));
        (r.Situacao, naoAtendeu.Texto).Should().Be((SituacaoDoRecado.Respondido, "Não conseguiu falar."));
        var falou = r.RegistrarRetorno(MeioDeContato.Telefone, true, "Remarcado para terça.", Joana, Agora.AddMinutes(50));
        (r.Situacao, r.Desfecho, r.ResolvidoPorNome, falou.Meio).Should().Be((SituacaoDoRecado.Resolvido, "Remarcado para terça.", "Joana Recepção", MeioDeContato.Telefone));
        RegrasDosRecados.Atrasado(r, Agora.AddDays(3)).Should().BeFalse("resolvido não atrasa");
        Action deNovo = () => r.Resolver("outra vez", Joana, Agora);
        deNovo.Should().Throw<RegraVioladaException>();
    }

    [Fact]
    public void Quem_recebe_e_quem_le_o_recado_de_saude()
    {
        var comum = Recado.Anotar(Dados(destino: DestinoDoRecado.Faturamento), Joana, Agora);
        RegrasDosRecados.Recebe(comum, null, AreasDoRecado.Faturamento).Should().BeTrue();
        RegrasDosRecados.Recebe(comum, null, AreasDoRecado.Financeiro | AreasDoRecado.Recepcao).Should().BeFalse("o recado do faturamento não é do financeiro nem da recepção");

        var saude = Recado.Anotar(Dados(saude: true), Joana, Agora);
        RegrasDosRecados.Recebe(saude, Profissional, AreasDoRecado.Nenhuma).Should().BeTrue();
        RegrasDosRecados.Recebe(saude, Guid.NewGuid(), AreasDoRecado.Recepcao | AreasDoRecado.Gerencia).Should().BeFalse("outro profissional não recebe");
        RegrasDosRecados.LeOConteudo(saude, Guid.NewGuid(), eODestinatario: true).Should().BeTrue("o profissional lê");
        RegrasDosRecados.LeOConteudo(saude, Joana.Id, eODestinatario: false).Should().BeTrue("quem anotou lê");
        RegrasDosRecados.LeOConteudo(saude, Guid.NewGuid(), eODestinatario: false).Should().BeFalse("outra recepcionista e a gerência não leem o recado de saúde");
        RegrasDosRecados.LeOConteudo(comum, Guid.NewGuid(), eODestinatario: false).Should().BeTrue();
    }

    [Fact]
    public void Prazo_de_retorno_do_convenio_vence_o_geral_e_zero_nao_da_retorno()
    {
        var consulta = Guid.NewGuid();
        var aurora = Guid.NewGuid();
        var vitalis = Guid.NewGuid();
        var prazos = new[]
        {
            PrazoDeRetorno.Definir(consulta, null, 30, Joana, Agora), PrazoDeRetorno.Definir(consulta, aurora, 20, Joana, Agora),
            PrazoDeRetorno.Definir(consulta, vitalis, 0, Joana, Agora),
        };
        RegrasDoRetorno.Dias(prazos, consulta, aurora).Should().Be(20);
        RegrasDoRetorno.Dias(prazos, consulta, null).Should().Be(30, "o particular usa o de todos");
        RegrasDoRetorno.Dias(prazos, consulta, Guid.NewGuid()).Should().Be(30);
        RegrasDoRetorno.Dias(prazos, consulta, vitalis).Should().Be(0);
        RegrasDoRetorno.Dias(prazos, Guid.NewGuid(), aurora).Should().BeNull("tipo sem prazo não gera retorno");
        RegrasDoRetorno.Dias(prazos, null, aurora).Should().BeNull("agendamento sem tipo não gera retorno");
        prazos[1].Desativar(Joana, Agora);
        RegrasDoRetorno.Dias(prazos, consulta, aurora).Should().Be(30, "desativado, volta a valer o de todos");
        Action negativo = () => PrazoDeRetorno.Definir(consulta, null, -1, Joana, Agora);
        negativo.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("dias");
    }

    [Fact]
    public void Retorno_do_direito_vence_no_prazo_e_sai_da_lista_quando_o_horario_e_marcado()
    {
        var paciente = Guid.NewGuid();
        var atendido = Agendamento.Marcar(paciente, Profissional, Hoje.AddDays(-25), new TimeOnly(9, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, Joana, Agora.AddDays(-30));
        RetornoDevido.DoDireito(atendido, 0, Joana, Agora).Should().BeNull("zero dias: não dá retorno");
        var r = RetornoDevido.DoDireito(atendido, 30, Joana, Agora)!;
        (r.Prazo, r.APartirDe, r.Origem).Should().Be((Hoje.AddDays(5), Hoje.AddDays(-24), OrigemDoRetorno.DireitoDeRetorno));
        RegrasDoRetorno.Estado(r, false, Hoje).Should().Be(EstadoDoRetorno.Vencendo);
        RegrasDoRetorno.Estado(r, false, Hoje.AddDays(-10)).Should().Be(EstadoDoRetorno.NoPrazo);
        RegrasDoRetorno.Estado(r, false, Hoje.AddDays(6)).Should().Be(EstadoDoRetorno.Vencido);
        RegrasDoRetorno.DiaParaAgendar(r, Hoje).Should().Be(Hoje);

        var marcado = Agendamento.Marcar(paciente, Profissional, Hoje.AddDays(3), new TimeOnly(9, 0), 30, TipoDeAgendamento.Retorno, null, false, null, null, Joana, Agora);
        RegrasDoRetorno.Cumpre(r, marcado).Should().BeTrue();
        RegrasDoRetorno.Estado(r, true, Hoje).Should().Be(EstadoDoRetorno.Marcado);
        var comOutro = Agendamento.Marcar(paciente, Guid.NewGuid(), Hoje.AddDays(3), new TimeOnly(9, 0), 30, TipoDeAgendamento.Retorno, null, false, null, null, Joana, Agora);
        RegrasDoRetorno.Cumpre(r, comOutro).Should().BeFalse("com outro profissional não cumpre");
        RegrasDoRetorno.Cumpre(r, atendido).Should().BeFalse("a própria consulta de origem não cumpre");
        marcado.Cancelar("O paciente desistiu", Joana, Agora);
        RegrasDoRetorno.Cumpre(r, marcado).Should().BeFalse("cancelado, o retorno volta a ser devido");

        Action semMotivo = () => r.Dispensar(" ", Joana, Agora);
        semMotivo.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("motivo");
        r.RegistrarContato("Não atendeu", Agora);
        r.Tentativas.Should().Be(1);
        r.Dispensar("Mudou de cidade", Joana, Agora);
        RegrasDoRetorno.Estado(r, false, Hoje).Should().Be(EstadoDoRetorno.Dispensado);
    }

    [Fact]
    public void Pedido_do_profissional_e_encaminhamento_para_especialidade()
    {
        var paciente = Guid.NewGuid();
        var pedido = RetornoDevido.Pedir(paciente, Profissional, null, null, 30, "Trazer os exames.", null, Hoje, Joana, Agora);
        (pedido.Origem, pedido.ProfissionalId, pedido.APartirDe, pedido.Prazo).Should().Be((OrigemDoRetorno.PedidoDoProfissional, Profissional, Hoje.AddDays(23), Hoje.AddDays(37)));

        var encaminhado = RetornoDevido.Pedir(paciente, Profissional, null, " Fisioterapia ", 10, null, null, Hoje, Joana, Agora);
        (encaminhado.Origem, encaminhado.ProfissionalId, encaminhado.Especialidade).Should().Be((OrigemDoRetorno.Encaminhamento, (Guid?)null, "Fisioterapia"));
        var comFisio = Agendamento.Marcar(paciente, Guid.NewGuid(), Hoje.AddDays(9), new TimeOnly(14, 0), 60, TipoDeAgendamento.Consulta, null, false, null, null, Joana, Agora);
        // v95 (dono, 29/11: "Retirar todo vínculo de especialidade"): o pedido antigo só com especialidade é cumprido por qualquer profissional.
        RegrasDoRetorno.Cumpre(encaminhado, comFisio).Should().BeTrue("sem profissional pedido, qualquer um serve");

        var outro = Guid.NewGuid();
        RetornoDevido.Pedir(paciente, Profissional, outro, null, 7, null, null, Hoje, Joana, Agora).Origem.Should().Be(OrigemDoRetorno.Encaminhamento);
        Action zero = () => RetornoDevido.Pedir(paciente, Profissional, null, null, 0, null, null, Hoje, Joana, Agora);
        zero.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("dias");
    }

    [Fact]
    public void Documento_anda_por_protocolo_e_a_retirada_guarda_so_o_final_do_documento()
    {
        var paciente = Guid.NewGuid();
        Action semPrometido = () => DocumentoParaEntregar.Protocolar(new DadosDoDocumento(paciente, TipoDoDocumentoParaEntregar.Relatorio, "Relatório", InicioDoDocumento.PedirAoProfissional,
            Profissional, null, null), Joana, Agora);
        semPrometido.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("prometido");
        Action semProfissional = () => DocumentoParaEntregar.Protocolar(new DadosDoDocumento(paciente, TipoDoDocumentoParaEntregar.Relatorio, "Relatório", InicioDoDocumento.PedirAoProfissional,
            null, Hoje.AddDays(2), null), Joana, Agora);
        semProfissional.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("profissional");

        var d = DocumentoParaEntregar.Protocolar(new DadosDoDocumento(paciente, TipoDoDocumentoParaEntregar.Laudo, "Ultrassom de abdome", InicioDoDocumento.PedirAoProfissional,
            Profissional, Hoje.AddDays(2), null), Joana, Agora);
        d.Protocolo.Should().MatchRegex("^2026-[0-9A-F]{6}$");
        d.Situacao.Should().Be(SituacaoDoDocumento.PedidoAoProfissional);
        RegrasDosDocumentos.Parado(d, Hoje).Should().BeNull();
        RegrasDosDocumentos.Parado(d, Hoje.AddDays(3)).Should().StartWith("Prometido para 14/11").And.Contain("cobre o profissional");
        Action entregarAntes = () => d.Entregar(new DadosDaEntrega(FormaDeEntrega.Retirado, QuemRetirou.OProprio, null, "RG 1234", null), Joana, Agora);
        entregarAntes.Should().Throw<RegraVioladaException>().Which.Message.Should().Contain("ainda não chegou");

        d.ChegouNaClinica(new Autor(Guid.NewGuid(), "Dra. Exemplo"), Agora);
        RegrasDosDocumentos.Parado(d, Hoje).Should().BeNull("chegou hoje");
        RegrasDosDocumentos.Parado(d, Hoje.AddDays(1)).Should().Contain("não foi avisado");
        d.RegistrarAviso(MeioDeContato.WhatsApp, Joana, Agora);
        RegrasDosDocumentos.Parado(d, Hoje.AddDays(30)).Should().Contain("não retirou");

        Action terceiroSemNome = () => d.Entregar(new DadosDaEntrega(FormaDeEntrega.Retirado, QuemRetirou.Autorizado, null, "RG 12.345.678-9", null), Joana, Agora);
        terceiroSemNome.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("nome");
        Action semDocumento = () => d.Entregar(new DadosDaEntrega(FormaDeEntrega.Retirado, QuemRetirou.OProprio, null, "RG 12", null), Joana, Agora);
        semDocumento.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("documento");
        d.Entregar(new DadosDaEntrega(FormaDeEntrega.Retirado, QuemRetirou.Autorizado, "Carlos Exemplo", "RG 12.345.678-9", null), Joana, Agora.AddHours(1));
        (d.Situacao, d.DocumentoDeQuemRetirou, d.RetiradoPorNome, d.EntreguePorNome).Should().Be((SituacaoDoDocumento.Entregue, "RG final 6789", "Carlos Exemplo", "Joana Recepção"));
        Action cancelarEntregue = () => d.Cancelar("engano", Joana, Agora);
        cancelarEntregue.Should().Throw<RegraVioladaException>();
    }

    [Fact]
    public void So_o_final_do_documento_e_o_envio_pedem_o_destino()
    {
        RegrasDosDocumentos.SoOFinal("RG 12.345.678-9").Should().Be("RG final 6789");
        RegrasDosDocumentos.SoOFinal("cpf: 000.000.001-91").Should().Be("CPF final 0191");
        RegrasDosDocumentos.SoOFinal("123456789").Should().Be("Doc. final 6789");
        RegrasDosDocumentos.SoOFinal("RG 12").Should().BeNull();
        RegrasDosDocumentos.SoOFinal(null).Should().BeNull();

        var d = DocumentoParaEntregar.Protocolar(new DadosDoDocumento(Guid.NewGuid(), TipoDoDocumentoParaEntregar.Receita, "Receita", InicioDoDocumento.JaNaClinica, null, null, null), Joana, Agora);
        Action semDestino = () => d.Entregar(new DadosDaEntrega(FormaDeEntrega.Email, null, null, null, " "), Joana, Agora);
        semDestino.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("enviadoPara");
        d.Entregar(new DadosDaEntrega(FormaDeEntrega.Email, null, null, null, "paciente@exemplo.invalido"), Joana, Agora);
        (d.Forma, d.EnviadoPara, d.DocumentoDeQuemRetirou).Should().Be((FormaDeEntrega.Email, "paciente@exemplo.invalido", (string?)null));
    }
}
