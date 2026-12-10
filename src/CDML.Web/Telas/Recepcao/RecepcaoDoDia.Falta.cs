using CDML.Aplicacao.Recepcao;
using CDML.Web.Design;
using P = CDML.Aplicacao.Recepcao.PermissoesDaRecepcao;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// A falta na Recepção do dia: registrar (B30) e, v110 (dono, 03/12/2026), desfazer quando o paciente chega depois. As frases e a
/// condição em FaltaDesfeitaNaTela; a regra no motor (Agendamento.DesfazerFalta). Arquivo à parte: a RecepcaoDoDia.razor não cresce.
/// </summary>
public partial class RecepcaoDoDia
{
    /// <summary>A falta conta na ficha e na regra do faltoso: pergunta antes (atos sem volta, #4). No dia, desfaz-se se o paciente chegar.</summary>
    private async Task RegistrarFaltaAsync(AgendamentoNaTela a)
    {
        if (!await Dialogos.ConfirmarAsync($"Registrar falta de {a.Paciente}?", "A falta conta na ficha e na regra do faltoso. Se o paciente chegar ainda hoje, dá para desfazer.", "Registrar falta", perigo: true)) return;
        // B30: a recusa da falta não tem campo na linha; AgirAsync a mostra como aviso (RecusaSemCampo), nunca silêncio.
        await AgirAsync(a, () => Servico.RegistrarFaltaAsync(a.AgendamentoId), null, "faltas", LinhasNaHora.Faltou(), "A falta");
    }

    /// <summary>
    /// B30 (UX): a falta só existe depois do horário marcado (a regra do domínio); antes disso a ação nem aparece. Quem avisou que não
    /// vem se cancela, com o motivo ("Cancelar…").
    /// </summary>
    private bool JaPassouDoHorario(AgendamentoNaTela a) =>
        a.Data < Relogio.Hoje || (a.Data == Relogio.Hoje && (a.SemHorario || TimeOnly.FromDateTime(Formato.NaClinica(Relogio.Agora).DateTime) >= a.Inicio));

    private bool PodeDesfazerAFalta(AgendamentoNaTela a) => FaltaDesfeitaNaTela.Pode(a, Relogio.Hoje, Usuario.Pode(P.RegistrarChegada));

    /// <summary>
    /// v110: "O paciente chegou?" (confirmação curta); desfeita, a linha volta na hora e o fluxo da chegada abre em seguida (com a
    /// pergunta "Como vai pagar hoje?" da v109): quem desfaz a falta é porque o paciente está no balcão. Fechar o fluxo não desfaz nada.
    /// </summary>
    private async Task DesfazerFaltaAsync(AgendamentoNaTela a)
    {
        if (!PodeDesfazerAFalta(a)) return;
        if (!await Dialogos.ConfirmarAsync(FaltaDesfeitaNaTela.Pergunta, FaltaDesfeitaNaTela.Explicacao(a), FaltaDesfeitaNaTela.Acao)) return;
        await AgirAsync(a, () => Servico.DesfazerFaltaAsync(a.AgendamentoId), null, null, FaltaDesfeitaNaTela.NaLinha(a), "A volta do horário");
        if (_naHora.Da(_leitura.Dado?.Itens, a.AgendamentoId) is { Aberto: true } voltou && PodeChegar(voltou)) await AbrirChegadaAsync(voltou);
    }

    /// <summary>
    /// Design e UX (v110): o giro de "gravando" só aparece na gravação de verdade, nunca enquanto a confirmação está aberta (o Botao
    /// mostra o giro enquanto o OnClick não termina, e o OnClick espera a resposta da pergunta). Falta e desfazer falta perguntam antes:
    /// o giro segue a gravação da linha (LinhasNaHora). As outras ações, nulo: o Botao decide como sempre.
    /// </summary>
    private bool? GiroDaAcao(AgendamentoNaTela a, string chave) => chave is "falta" or "desfazer-falta" or "desfazer-atendido" ? _naHora.Grava(a.AgendamentoId) : null;

    /// <summary>
    /// O aviso do que foi gravado: o sucesso de 5 s, com o nome do paciente. A falta desfeita num horário já ocupado (encaixe) pede
    /// uma ação: sai em atenção e fica até fechar (Design e UX, v110).
    /// </summary>
    private void Avisar(AgendamentoNaTela a, string mensagem, Func<Task>? desfazer = null)
    {
        if (FaltaDesfeitaNaTela.PedeAtencao(mensagem)) Notificacoes.Atencao(mensagem);
        else Notificacoes.Sucesso(mensagem.Contains(a.Paciente, StringComparison.Ordinal) || mensagem.EndsWith(')') ? mensagem : $"{mensagem} {a.Paciente}.", desfazer);
    }
}
