using CDML.Aplicacao.Crm;
using CDML.Dominio.Crm;

namespace CDML.Web.Contratos;

/// <summary>O CRM nas telas (lista de relacionamento, contato, aba da ficha). A regra é de <see cref="IServicoDoCrm"/>; aqui só a tradução.</summary>
public interface ICrmNaTela
{
    Task<PainelDoCrm> PainelAsync(FiltroDoCrm? filtro = null, CancellationToken ct = default);

    Task<ContatoDetalhado?> ContatoAsync(Guid contatoId, CancellationToken ct = default);

    Task<ContatoDetalhado?> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default);

    Task<ResultadoDaAcao> CriarContatoAsync(DadosDoContato dados, CancellationToken ct = default);

    Task<ResultadoDaAcao> AlterarContatoAsync(Guid contatoId, DadosDoContato dados, CancellationToken ct = default);

    Task<ResultadoDaAcao> AssumirAsync(Guid contatoId, CancellationToken ct = default);

    Task<ResultadoDaAcao> RegistrarAsync(Guid contatoId, TipoDeInteracao tipo, string? texto, CancellationToken ct = default);

    Task<ResultadoDaAcao> PedirConfirmacaoAsync(Guid agendamentoId, CancellationToken ct = default);

    Task<ResultadoDaAcao> RegistrarRespostaAsync(Guid agendamentoId, RespostaDaConfirmacao resposta, CancellationToken ct = default);
}
