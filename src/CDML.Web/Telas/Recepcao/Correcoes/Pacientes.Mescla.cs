using CDML.Aplicacao.Recepcao;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// A mescla de cadastros duplicados e, desde a v118 (M7), o pedido de mescla da recepção ao gerente. Arquivo à parte: a
/// Pacientes.razor é grande e não cresce (conferir-tamanho; revisão da Qualidade).
/// </summary>
public partial class Pacientes
{
    private void AbrirMescla(FichaDoPaciente f, bool pedido = false) { _mescla = new FormularioDaMescla { FicaId = f.PacienteId, Fica = f.Dados.NomeSocial ?? f.Dados.Nome, Pedido = pedido }; _rMescla = null; }

    /// <summary>v118 (M7): o gerente abre a mescla já com o duplicado e o motivo do pedido; confere a prévia e mescla.</summary>
    private async Task ConferirPedidoAsync(FichaDoPaciente f, PedidoDeMesclaNaFicha pm)
    {
        AbrirMescla(f);
        _mescla!.SaiId = pm.DuplicadoId;
        _mescla.Sai = pm.Duplicado;
        _mescla.Motivo = pm.Motivo;
        await PreverMesclaAsync(pm.DuplicadoId);
    }

    private async Task PedirMesclaAsync()
    {
        if (_mescla is not { SaiId: { } sai, Pedido: true } me) return;
        _rMescla = await Servico.PedirMesclaAsync(me.FicaId, sai, me.Motivo);
        if (!_rMescla.Ok) return;
        Notificacoes.Sucesso(_rMescla.Mensagem);
        _mescla = null;
        await LerFichaAsync(me.FicaId);
    }

    private async Task PreverMesclaAsync(Guid saiId)
    {
        if (_mescla is not { Pedido: false } me) return;
        var r = await Servico.PreverMesclaAsync(me.FicaId, saiId);
        _rMescla = r.Resultado.Ok ? null : r.Resultado;
        me.Previsao = r.Previsao;
    }

    private async Task MesclarAsync()
    {
        if (_mescla is not { SaiId: { } sai } me) return;
        // A mescla não se separa depois (atos sem volta, #9): pergunta antes, com os dois nomes.
        if (!await Dialogos.ConfirmarAsync($"Mesclar {me.Sai ?? "o cadastro"} em {me.Fica ?? "este cadastro"}?",
                $"Agenda, contas e prontuário de {me.Sai ?? "o outro cadastro"} passam para {me.Fica ?? "este"}, e o cadastro que sai fica desativado; não se separa depois.",
                "Mesclar os cadastros", perigo: true)) return;
        _rMescla = await Servico.MesclarAsync(me.FicaId, sai, me.Motivo);
        if (!_rMescla.Ok) return;
        Notificacoes.Sucesso(_rMescla.Mensagem);
        _mescla = null;
        await CarregarAsync();
        _escolhido = me.FicaId;
        await LerFichaAsync(me.FicaId);
    }

    private sealed class FormularioDaMescla
    {
        public Guid FicaId { get; set; }
        public string? Fica { get; set; }
        public Guid? SaiId { get; set; }
        public string? Sai { get; set; }
        public PrevisaoDaMescla? Previsao { get; set; }
        public string? Motivo { get; set; }

        /// <summary>v118 (M7): a recepção pede a mescla ao gerente (sem prévia; nada passa agora).</summary>
        public bool Pedido { get; set; }
    }
}
