using Microsoft.AspNetCore.Components;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// Agenda por comando escrito (docs/decisoes/agenda-por-comando.md): o guia de agendar de sempre, aberto pelo Ctrl K com o que veio da
/// frase. Arquivo à parte: a FluxoPacienteNovoEAgendar.razor não cresce (conferir-tamanho).
/// </summary>
public partial class FluxoPacienteNovoEAgendar
{
    /// <summary>O que veio da frase, para conferir ao lado (nulo: não veio do comando).</summary>
    [Parameter] public IReadOnlyList<CDML.Aplicacao.Recepcao.ComandoDaAgenda.ConferenciaDoComando>? DoComando { get; set; }

    /// <summary>O nome digitado, quando não achou um paciente só (vários: a busca já mostra; nenhum: o pré-cadastro com ele).</summary>
    [Parameter] public string? BuscaDoPaciente { get; set; }
}
