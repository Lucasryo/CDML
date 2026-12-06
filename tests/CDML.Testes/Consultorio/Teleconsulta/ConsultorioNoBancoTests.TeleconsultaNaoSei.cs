using CDML.Aplicacao.Consultorio.Teleconsulta;
using CDML.Dominio.Consultorio.Teleconsulta;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// DX 8, a terceira resposta: o servidor de vídeo não respondeu ("não sei"). Nenhum adaptador real a devolve hoje, então um
/// adaptador falso a devolve aqui. A tela recebe a frase de "tente de novo" (nunca "recusada"), nada é gravado como sala aberta,
/// nada vai para a trilha e o pedido não é repetido sozinho. Quinta, 12/11/2026. Dados fictícios.
/// </summary>
public partial class ConsultorioNoBancoTests
{
    /// <summary>O servidor de vídeo que nunca responde: toda abertura volta "não sei". Conta quantas vezes foi chamado.</summary>
    private sealed class SalaQueNaoResponde : ISalaDeVideo
    {
        public int Aberturas { get; private set; }

        public string Adaptador => "jitsi";

        public bool Configurada => true;

        public bool PedeLinkExterno => false;

        public string? Pendencia => null;

        public Task<ResultadoDaSala> AbrirAsync(PedidoDaSala pedido, CancellationToken ct = default)
        {
            Aberturas++;
            return Task.FromResult(ResultadoDaSala.NaoSei("sem resposta do servidor de vídeo (tempo esgotado)"));
        }

        public Task<RespostaDaSalaDeVideo> EncerrarAsync(string sala, CancellationToken ct = default) => Task.FromResult(RespostaDaSalaDeVideo.NaoSei);
    }

    [FatoComBanco]
    public async Task Sala_que_nao_responde_diz_tente_de_novo_nunca_recusada_e_nada_e_gravado_como_aberta()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await LigarTeleconsultaAsync(a);
        var ag = await MarcadoEmAsync(c, Hoje, 14);
        var naoResponde = new SalaQueNaoResponde();
        var tele = Tele(a, naoResponde);

        Recepcao(c);
        (await tele.MarcarAsync(ag, true)).Sucesso.Should().BeTrue();
        (await tele.AceitarAsync(c.Paciente, ag)).Sucesso.Should().BeTrue();
        a.Relogio.Hora = new TimeOnly(13, 52);
        var trilhaAntes = await a.Banco().Set<RegistroDeAuditoria>().CountAsync();

        // O paciente, dentro da janela: a frase de "não sei", não a de recusa nem o motivo técnico do adaptador.
        var paciente = await tele.EntrarComoPacienteAsync(c.Paciente, ag);
        (paciente.Sucesso, paciente.Mensagem).Should().Be((false, ServicoDaTeleconsulta.FraseNaoSei));
        paciente.Valor.Should().BeNull();
        paciente.Mensagem.Should().NotContainEquivalentOf("recus").And.NotContain("tempo esgotado");

        // O médico do horário: a mesma frase; a tela de atendimento continua oferecendo o botão (tentar de novo é dele).
        Dra(c);
        var medico = await tele.AbrirComoMedicoAsync(ag);
        (medico.Sucesso, medico.Mensagem).Should().Be((false, ServicoDaTeleconsulta.FraseNaoSei));
        medico.Mensagem.Should().NotContainEquivalentOf("recus");
        var noAtendimento = (await tele.DoAtendimentoAsync(ag))!;
        (noAtendimento.PodeAbrir, noAtendimento.SalaAberta).Should().Be((true, false));

        // Nada gravado como sala aberta, nada na trilha, e cada clique chamou o servidor uma vez só (nada repetido sozinho).
        var gravada = await a.Banco().Set<TeleconsultaDoAgendamento>().AsNoTracking().SingleAsync();
        gravada.Sala.Should().BeNull();
        gravada.SalaAberta.Should().BeFalse();
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync()).Should().Be(trilhaAntes);
        naoResponde.Aberturas.Should().Be(2);
    }
}
