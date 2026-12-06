using CDML.Aplicacao.Consultorio.Teleconsulta;
using CDML.Dominio.Consultorio.Teleconsulta;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// v115, revisão de concorrência: o paciente pede para entrar na sala já aberta; enquanto o servidor de vídeo responde, a médica
/// encerra a sala (outra tela, outro DbContext). Entrar na sala aberta não muda a linha, então a versão não segura nada: o serviço
/// relê a linha depois do servidor e não entrega o link da sala encerrada. Prova negativa: sem a releitura, o paciente recebe o
/// link. Quinta, 12/11/2026. Dados fictícios; o servidor de vídeo é falso (nada chama a rede).
/// </summary>
public partial class ConsultorioNoBancoTests
{
    /// <summary>Servidor de vídeo falso: sempre a mesma sala; uma vez, roda <see cref="NoMeio"/> antes de responder.</summary>
    private sealed class SalaQueDemora : ISalaDeVideo
    {
        public Func<Task>? NoMeio { get; set; }

        public string Adaptador => "jitsi";

        public bool Configurada => true;

        public bool PedeLinkExterno => false;

        public string? Pendencia => null;

        public async Task<ResultadoDaSala> AbrirAsync(PedidoDaSala pedido, CancellationToken ct = default)
        {
            if (NoMeio is { } antes)
            {
                NoMeio = null;
                await antes();
            }

            var sala = pedido.SalaAberta ?? "sala-ficticia-" + Guid.NewGuid().ToString("N")[..8];
            return ResultadoDaSala.Pronta(new SalaDeVideo(sala, new Uri($"{ServidorDeVideo}/{sala}#medico"), new Uri($"{ServidorDeVideo}/{sala}")));
        }

        public Task<RespostaDaSalaDeVideo> EncerrarAsync(string sala, CancellationToken ct = default) => Task.FromResult(RespostaDaSalaDeVideo.Pronta);
    }

    [FatoComBanco]
    public async Task Sala_encerrada_enquanto_o_servidor_de_video_responde_nao_entrega_o_link_ao_paciente()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await LigarTeleconsultaAsync(a);
        var ag = await MarcadoEmAsync(c, Hoje, 14);
        var demora = new SalaQueDemora();
        var doPaciente = Tele(a, demora);

        Recepcao(c);
        (await doPaciente.MarcarAsync(ag, true)).Sucesso.Should().BeTrue();
        (await doPaciente.AceitarAsync(c.Paciente, ag)).Sucesso.Should().BeTrue();
        a.Relogio.Hora = new TimeOnly(13, 52);
        var primeira = await doPaciente.EntrarComoPacienteAsync(c.Paciente, ag);
        primeira.Sucesso.Should().BeTrue(primeira.Mensagem);

        // O paciente cai e entra de novo (a sala está aberta); no meio da resposta do servidor, a médica encerra em outra tela.
        Dra(c);
        var daMedica = Tele(a, demora);
        demora.NoMeio = async () => (await daMedica.EncerrarAsync(ag)).Sucesso.Should().BeTrue();
        doPaciente = Tele(a, demora);
        var segunda = await doPaciente.EntrarComoPacienteAsync(c.Paciente, ag);
        (segunda.Sucesso, segunda.Mensagem).Should().Be((false, ServicoDaTeleconsulta.FraseEncerradaPeloProfissional));
        segunda.Valor.Should().BeNull("o link da sala encerrada não sai");

        var gravada = await a.Banco().Set<TeleconsultaDoAgendamento>().AsNoTracking().SingleAsync();
        (gravada.SalaAberta, gravada.SalaEncerradaEm).Should().Be((false, a.Relogio.Agora), "a entrada não desfaz o encerramento");
        (await a.Banco().Set<CDML.Dominio.Financeiro.RegistroDeAuditoria>().AsNoTracking().CountAsync(r => r.Acao == "portal.teleconsulta.entrou"))
            .Should().Be(1, "só a primeira entrada vai para a trilha");
    }
}
