using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.Relacionamento;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Crm;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v100 (dono, 01/12/2026), no banco de verdade: o clique num botão do WhatsApp do balcão grava na trilha do horário quem abriu e
/// quando (o contato do agendamento), e a fila do dia traz isso para o selo da linha; os textos da clínica vêm do modelo do WhatsApp
/// com a finalidade do balcão. Hoje é sexta, 27/11/2026; o horário é da segunda, 30/11. Dados fictícios.
/// </summary>
public class WhatsAppDoBalcaoNoBancoTests
{
    private static readonly DateOnly Sexta = new(2026, 11, 27);
    private static readonly DateOnly Segunda = new(2026, 11, 30);

    [FatoComBanco]
    public async Task O_clique_grava_na_trilha_e_a_fila_traz_o_selo_e_os_textos_da_clinica()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Sexta);
        await a.PlanoInicialAsync();
        await a.EspecialidadesDoCatalogoAsync();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(
            new DadosDoProfissional("Dra. Exemplo WhatsApp", "CRM", "765411", "SP", "225125", "Clínica geral"))).Valor;
        a.Usuario.Entrar("Joana Recepção", [PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.ConfigurarAgenda]);
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Zap", null, new DateOnly(1980, 1, 2), null,
            SexoDoPaciente.NaoInformado, "(11) 98765-0001", null, null, null, false, false, false, null, null, null, null, null, null, false))).Valor;
        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, Segunda, new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        var id = marcado.Valor!.AgendamentoId;

        var consultas = a.Servico<IConsultasDaRecepcao>();
        (await consultas.FilaAsync(Segunda)).PeloWhatsApp.Should().BeEmpty("nada foi aberto ainda");

        var r = await a.Servico<IServicoDaMarcacao>().RegistrarContatoAsync(id, MeioDoContato.WhatsApp, ResultadoDoContato.MensagemAberta,
            WhatsAppDoBalcao.Observacao(MensagemDoBalcao.PedidoDeConfirmacao));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var selo = (await consultas.FilaAsync(Segunda)).PeloWhatsApp[id];
        (selo.Mensagem, selo.Por).Should().Be((MensagemDoBalcao.PedidoDeConfirmacao, "Joana Recepção"));
        // Um contato que não é do balcão (ligou, não atendeu) não vira selo de WhatsApp.
        (await a.Servico<IServicoDaMarcacao>().RegistrarContatoAsync(id, MeioDoContato.Telefone, ResultadoDoContato.NaoAtendeu, null)).Sucesso.Should().BeTrue();
        (await consultas.FilaAsync(Segunda)).PeloWhatsApp[id].Mensagem.Should().Be(MensagemDoBalcao.PedidoDeConfirmacao);

        // Os textos: sem modelo, os padrões (nulos); com o modelo ativo da finalidade do balcão, o da clínica.
        var relacionamento = a.Servico<IConsultasDoRelacionamento>();
        (await relacionamento.TextosDoBalcaoAsync()).Valor!.Aviso.Should().BeNull();
        var banco = a.Banco();
        banco.Add(ModeloDeWhatsAppDoCrm.Criar("aviso_do_balcao", "pt_BR", CategoriaDoModeloDoCrm.Utilidade, FinalidadeDoModeloDoCrm.AvisoPeloBalcao,
            "Olá, {{primeiro_nome}}! Até {{data}}.", null, new Autor(null, "Gerente Exemplo"), DateTimeOffset.Now));
        await banco.SaveChangesAsync();
        var textos = (await relacionamento.TextosDoBalcaoAsync()).Valor!;
        textos.Aviso.Should().Be("Olá, {{primeiro_nome}}! Até {{data}}.");
        textos.PedidoDeConfirmacao.Should().BeNull("sem modelo do pedido, vale o padrão");
    }
}
