using CDML.Aplicacao.Analise.Satisfacao;
using CDML.Aplicacao.Portal.DepoisDaConsulta;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Web.Previa;

/// <summary>
/// v111 na prévia: o "Depois da consulta" e a Satisfação são os serviços de verdade sobre os dados fictícios. Na primeira leitura,
/// algumas consultas realizadas da semente ganham nota e comentário (fictícios), para a visão não abrir vazia.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    private bool _avaliacoesSemeadas;

    public IServicoDepoisDaConsulta DepoisDaConsulta(IServiceProvider sp)
    {
        var (dados, _, relogio) = Partes(sp);
        return new ServicoDepoisDaConsulta(dados, relogio, PortalDoPaciente(sp), sp.GetService<CDML.Aplicacao.Recursos.IServicoDeRecursos>());
    }

    public IServicoDaSatisfacao Satisfacao(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        lock (_trava)
        {
            if (!_avaliacoesSemeadas)
            {
                _avaliacoesSemeadas = true;
                SemearAvaliacoes(dados, relogio.Agora);
            }
        }

        return new ServicoDaSatisfacao(dados, usuario);
    }

    private static void SemearAvaliacoes(DadosEmMemoria d, DateTimeOffset agora)
    {
        (int Nota, string? Comentario)[] respostas =
        [
            (10, "Atendimento ótimo, a médica explicou tudo com calma."), (9, "Fui atendida no horário. Recepção atenciosa."), (10, null),
            (8, "Bom atendimento, mas a espera foi longa."), (4, "Esperei mais de uma hora e ninguém avisou do atraso."), (9, null),
            (7, "Atendimento bom. O estacionamento é difícil."), (10, "Recepção rápida e atendimento excelente."), (6, "A espera na recepção foi grande."),
        ];
        var realizadas = d.Ler<Agendamento>().Where(a => a.Situacao == SituacaoDoAgendamento.Atendido).OrderByDescending(a => a.Data).ThenBy(a => a.Inicio)
            .Take(respostas.Length).ToList();
        for (var i = 0; i < realizadas.Count; i++)
        {
            var a = realizadas[i];
            if (d.Ler<AvaliacaoDaConsulta>().Any(x => x.AgendamentoId == a.Id)) continue;
            d.Por(AvaliacaoDaConsulta.Responder(a, respostas[i].Nota, respostas[i].Comentario, a.Data, agora));
        }
    }
}
