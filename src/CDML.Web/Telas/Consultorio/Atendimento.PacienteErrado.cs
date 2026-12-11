using CDML.Aplicacao.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Design;

namespace CDML.Web.Telas.Consultorio;

/// <summary>
/// v118 (A7): "Lançado no paciente errado". Quem atendeu marca o registro finalizado, diz o motivo e escolhe para onde vai a
/// cópia (outro atendimento seu no mesmo dia) ou "Não copiar". A regra mora no serviço; a tela só pergunta e mostra.
/// </summary>
public partial class Atendimento
{
    private const string NaoCopiar = "nao-copiar";

    private bool _pacienteErradoAberto;
    private IReadOnlyList<DestinoDaCopia>? _destinosDaCopia;
    private string? _motivoPacienteErrado, _destinoPacienteErrado, _destinoFaltando;
    private ResultadoDaAcao? _rPacienteErrado;

    private async Task AbrirPacienteErradoAsync()
    {
        if (_a is not { } a) return;
        (_motivoPacienteErrado, _destinoPacienteErrado, _destinoFaltando, _rPacienteErrado, _destinosDaCopia) = (null, null, null, null, null);
        _pacienteErradoAberto = true;
        _destinosDaCopia = await Servico.DestinosDaCopiaAsync(a.Id);
    }

    private void FecharPacienteErrado() => _pacienteErradoAberto = false;

    private List<Opcao> OpcoesDeDestino() =>
        [new(NaoCopiar, "Não copiar"),
         .. (_destinosDaCopia ?? []).Select(d => new Opcao(d.AtendimentoId.ToString(), $"{d.Paciente} · {d.Hora.ToString("HH:mm", Formato.PtBr)}{(d.Aberto ? " · em atendimento" : " · finalizado")}"))];

    private async Task MarcarPacienteErradoAsync()
    {
        if (_a is not { } a) return;
        _destinoFaltando = null;
        // Com paciente para escolher, a escolha é explícita: nunca um palpite de "não copiar".
        if (_destinosDaCopia is { Count: > 0 } && _destinoPacienteErrado is null)
        {
            _destinoFaltando = "Escolha o paciente certo ou \"Não copiar\".";
            return;
        }
        Guid? destino = Guid.TryParse(_destinoPacienteErrado, out var d) ? d : null;
        _rPacienteErrado = await Servico.MarcarNoPacienteErradoAsync(a.Id, _motivoPacienteErrado, destino);
        if (!_rPacienteErrado.Ok) return;
        Notificacoes.Sucesso(_rPacienteErrado.Mensagem);
        _pacienteErradoAberto = false;
        _rPacienteErrado = null;
        await CarregarAsync();
    }
}
