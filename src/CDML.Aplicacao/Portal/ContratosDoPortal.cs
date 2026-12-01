using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Portal;

/// <summary>Quem entrou no portal: o acesso, o paciente e o carimbo que a sessão guarda. Troca pendente bloqueia as outras telas.</summary>
public sealed record SessaoDoPortal(Guid AcessoId, Guid PacienteId, string Nome, string PrimeiroNome, Guid Carimbo, bool TrocarSenha);

/// <summary>O resultado da entrada: a sessão, ou a frase (que nunca diz se o usuário existe).</summary>
public sealed record EntradaNoPortal(SessaoDoPortal? Sessao, string? Frase);

/// <param name="PeloPacote">Coberta por um pacote já pago: o portal mostra "Pacote · já pago" e nunca a cobra (B62, 01/12/2026).</param>
public sealed record ConsultaNoPortal(Guid AgendamentoId, DateOnly Data, TimeOnly Inicio, string Profissional, string Tipo, string Situacao, bool Futura,
    bool Particular, bool Pago, bool PeloPacote = false);

/// <summary>Um documento do paciente: receita, atestado, pedido de exame, laudo/encaminhamento ou recibo.</summary>
public sealed record DocumentoNoPortal(string Tipo, Guid Id, string Titulo, DateOnly Data, string Profissional);

public sealed record LinhaDoDocumento(string Rotulo, string Texto);

/// <summary>O documento para ver e imprimir em A4 no portal (só leitura, só do próprio paciente).</summary>
public sealed record DocumentoParaImprimir(string Tipo, Guid Id, string Titulo, DateOnly Data, string Profissional, string Paciente, string? Codigo,
    IReadOnlyList<string> Itens, IReadOnlyList<LinhaDoDocumento> Linhas);

/// <summary>
/// O que o paciente tem para pagar, com o PIX quando a clínica configurou a chave. <paramref name="AgendamentoId"/>: o horário de
/// que a cobrança é (a conta prevista ou o valor da tabela), para o pedido aceito mostrar o PIX dele.
/// </summary>
public sealed record PendenciaNoPortal(string Chave, string Descricao, DateOnly? Data, decimal Valor, PixGerado? Pix, string? SemPix, Guid? AgendamentoId = null);

/// <summary>Um profissional com agenda aberta no portal. v95 (dono, 29/11): a especialidade sai (fica nula, sem uso).</summary>
public sealed record ProfissionalNoPortal(Guid Id, string Nome, int DuracaoEmMinutos, string? Especialidade = null);

public sealed record MarcacaoNoPortal(Guid AgendamentoId, DateOnly Data, TimeOnly Inicio, string Profissional, decimal? Valor, PixGerado? Pix, string FraseDoPagamento);

public sealed record InicioDoPortal(ConsultaNoPortal? Proxima, int ConsultasFuturas, int Documentos, decimal TotalAPagar, int Pendencias);

/// <summary>
/// O portal do paciente (decisão do dono, 19/11/2026). Toda leitura recebe o paciente DA SESSÃO e filtra por ele: um paciente
/// nunca lê consulta, documento ou cobrança de outro. Nenhuma permissão da equipe vale aqui, e nenhuma é pedida.
/// </summary>
public interface IServicoDoPortalDoPaciente
{
    Task<EntradaNoPortal> EntrarAsync(string? usuario, string? senha, CancellationToken ct = default);

    /// <summary>A sessão continua valendo? Nulo quando o acesso foi desativado ou a senha mudou (o carimbo é outro).</summary>
    Task<SessaoDoPortal?> SessaoAsync(Guid acessoId, Guid carimbo, CancellationToken ct = default);

    /// <summary>Sair do portal encerra a sessão no servidor (pentest 20/11): troca o carimbo, e um cookie copiado antes deixa de valer.</summary>
    Task SairAsync(Guid acessoId, CancellationToken ct = default);

    Task<Resultado<SessaoDoPortal>> TrocarSenhaAsync(Guid acessoId, string? atual, string? nova, string? confirmacao, CancellationToken ct = default);

    Task<InicioDoPortal> InicioAsync(Guid pacienteId, CancellationToken ct = default);

    Task<IReadOnlyList<ConsultaNoPortal>> ConsultasAsync(Guid pacienteId, CancellationToken ct = default);

    Task<IReadOnlyList<DocumentoNoPortal>> DocumentosAsync(Guid pacienteId, CancellationToken ct = default);

    Task<DocumentoParaImprimir?> DocumentoAsync(Guid pacienteId, string tipo, Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<PendenciaNoPortal>> PendenciasAsync(Guid pacienteId, CancellationToken ct = default);

    Task<IReadOnlyList<ProfissionalNoPortal>> ProfissionaisAsync(CancellationToken ct = default);

    Task<IReadOnlyList<TimeOnly>> HorariosLivresAsync(Guid profissionalId, DateOnly data, CancellationToken ct = default);

    Task<Resultado<MarcacaoNoPortal>> MarcarAsync(Guid pacienteId, Guid profissionalId, DateOnly data, TimeOnly inicio, CancellationToken ct = default);
}

public static class RegrasDoPortal
{
    /// <summary>Até quantos dias à frente o paciente marca pelo portal.</summary>
    public const int DiasParaMarcar = 60;

    /// <summary>Quantos horários em aberto um paciente pode ter marcados pelo portal ao mesmo tempo (o resto, pela recepção).</summary>
    public const int MarcacoesAbertasNoPortal = 3;

    public const string AutorDoPortal = "Portal do paciente";

    public static string RotuloDaSituacao(SituacaoDoAgendamento s) => s switch
    {
        SituacaoDoAgendamento.Agendado => "Marcada",
        SituacaoDoAgendamento.Confirmado => "Confirmada",
        SituacaoDoAgendamento.Chegou => "Na clínica",
        SituacaoDoAgendamento.EmAtendimento => "Em atendimento",
        SituacaoDoAgendamento.Atendido => "Realizada",
        SituacaoDoAgendamento.Faltou => "Falta",
        SituacaoDoAgendamento.Cancelado => "Cancelada",
        _ => s.ToString(),
    };
}
