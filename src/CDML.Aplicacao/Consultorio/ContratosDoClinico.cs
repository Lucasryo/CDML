using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Consultorio;

namespace CDML.Aplicacao.Consultorio;

// ─────────── O núcleo clínico: alergias e problemas, medicamentos, central de documentos e leituras do prontuário ───────────
//
// LGPD: alergias, problemas e o conteúdo dos documentos são do prontuário (só o profissional de saúde ligado lê). A conferência
// de um papel pelo código é aberta a quem tem o código e não leva dado clínico. A leitura do prontuário fica registrada (quem,
// quando, o quê), e só a gestão lê esse registro.

/// <summary>Uma alergia ou um problema do paciente, como a ficha e a receita mostram.</summary>
public sealed record AlergiaOuProblemaNaTela(
    Guid Id,
    TipoDeProblema Tipo,
    string Descricao,
    GravidadeDaAlergia? Gravidade,
    SituacaoDoProblema Situacao,
    string RegistradoPor,
    DateTimeOffset RegistradoEm,
    string? AlteradoPor,
    DateTimeOffset? AlteradoEm,
    string? MotivoDoEngano,
    string? Cid = null,
    DateOnly? Desde = null,
    bool Acompanhar = false);

/// <summary>O que o profissional informa. <paramref name="Gravidade"/> só vale para alergia.</summary>
public sealed record AlergiaOuProblemaInformado(TipoDeProblema Tipo, string? Descricao, GravidadeDaAlergia? Gravidade = null,
    string? Cid = null, DateOnly? Desde = null, bool Acompanhar = false);

/// <summary>Um item da receita que bate com uma alergia ativa: a tela pede confirmação (não bloqueia).</summary>
public sealed record AlertaDeAlergia(int IndiceDoItem, string Item, Guid AlergiaId, string Alergia, GravidadeDaAlergia? Gravidade);

/// <summary>Um medicamento da base (DCB ou o catálogo da clínica). O texto livre na receita continua valendo.</summary>
public sealed record MedicamentoNaBusca(string Id, string Nome, string? Apresentacao, string? PrincipioAtivo);

/// <summary>
/// Uma linha da central de documentos. <paramref name="Numero"/>: "2026/0042", sequencial por ano. <paramref name="Profissional"/> é quem
/// ASSINA; <paramref name="EmitidoEmNome"/> diz que outra pessoa (<paramref name="EmitidoPorNome"/>, o Master) emitiu em nome dele: a lista
/// mostra, a folha não. v119 ("Corrigir"): <paramref name="CorrigeNumero"/> é o nº que este documento corrige; <paramref name="SubstituidoPorNumero"/>,
/// o nº que substituiu este (que ficou cancelado); <paramref name="Corrige"/>, que o usuário pode corrigi-lo (a mesma regra do núcleo).
/// </summary>
public sealed record DocumentoNaCentral(
    Guid Id,
    TipoNaCentral Tipo,
    string Titulo,
    string Numero,
    string Codigo,
    Guid PacienteId,
    string Paciente,
    string Profissional,
    DateTimeOffset EmitidoEm,
    SituacaoNaCentral Situacao,
    DateTimeOffset? CanceladoEm,
    string? CanceladoPor,
    string? MotivoDoCancelamento,
    int SegundasVias,
    Guid? OrigemId = null,
    Guid? AtendimentoId = null,
    bool EmitidoEmNome = false,
    string? EmitidoPorNome = null,
    Guid? AssinanteId = null,
    string? CorrigeNumero = null,
    string? SubstituidoPorNumero = null,
    bool Corrige = false);

/// <summary>A 2ª via: o conteúdo guardado na emissão, igual ao papel original (mais a marca "2ª via").</summary>
public sealed record SegundaVia(DocumentoNaCentral Documento, string Conteudo);

/// <summary>
/// A conferência pelo código, aberta a quem tem o papel na mão: tipo, data, profissional, as iniciais do paciente e a situação.
/// Nunca o conteúdo clínico.
/// </summary>
/// v119: <paramref name="SubstituidoPorNumero"/> vem quando o documento foi corrigido ("cancelado, substituído pelo nº X").
public sealed record ConferenciaDoDocumento(TipoNaCentral Tipo, string Titulo, string Numero, DateOnly EmitidoEm, string Profissional, string IniciaisDoPaciente,
    SituacaoNaCentral Situacao, DateOnly? CanceladoEm, string? SubstituidoPorNumero = null);

/// <summary>Uma leitura do prontuário registrada (LGPD).</summary>
/// <param name="Vezes">Quantas leituras iguais (mesma pessoa, paciente e lugar, poucos minutos entre uma e outra) esta linha junta.
/// O registro de cada leitura fica no banco; só a lista as junta (teste do gestor, 24/11, G14).</param>
public sealed record LeituraDoProntuarioNaTela(Guid Id, DateTimeOffset Quando, Guid? UsuarioId, string Usuario, Guid PacienteId, string Paciente, OndeFoiLido Onde, string? Detalhe,
    int Vezes = 1, DateTimeOffset? Desde = null)
{
    /// <summary>A janela em que leituras iguais seguidas viram uma linha.</summary>
    public static readonly TimeSpan JanelaDeRepeticao = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Junta as leituras repetidas: mesma pessoa, mesmo paciente e mesmo lugar, cada uma até <see cref="JanelaDeRepeticao"/> da
    /// anterior. A linha guarda a mais recente, quantas foram (<see cref="Vezes"/>) e a primeira (<see cref="Desde"/>). Ordem: mais recente primeiro.
    /// </summary>
    public static IReadOnlyList<LeituraDoProntuarioNaTela> JuntarRepetidas(IEnumerable<LeituraDoProntuarioNaTela> leituras)
    {
        ArgumentNullException.ThrowIfNull(leituras);
        var juntas = new List<LeituraDoProntuarioNaTela>();
        foreach (var l in leituras.OrderByDescending(x => x.Quando))
        {
            var ultima = juntas.Count == 0 ? null : juntas[^1];
            if (ultima is not null && ultima.UsuarioId == l.UsuarioId && ultima.Usuario == l.Usuario && ultima.PacienteId == l.PacienteId && ultima.Onde == l.Onde
                && (ultima.Desde ?? ultima.Quando) - l.Quando <= JanelaDeRepeticao)
            {
                juntas[^1] = ultima with { Vezes = ultima.Vezes + l.Vezes, Desde = l.Desde ?? l.Quando };
            }
            else
            {
                juntas.Add(l);
            }
        }

        return juntas;
    }
}

/// <summary>O filtro da leitura do registro: por paciente, por usuário e período (o período é obrigatório, até 92 dias).</summary>
public sealed record FiltroDeLeituras(DateOnly De, DateOnly Ate, Guid? PacienteId = null, Guid? UsuarioId = null);

/// <summary>Os atos do núcleo clínico.</summary>
public interface IServicoDoClinico
{
    Task<Resultado<Guid>> AdicionarProblemaAsync(Guid pacienteId, AlergiaOuProblemaInformado informado, CancellationToken ct = default);

    Task<Resultado> ResolverProblemaAsync(Guid problemaId, CancellationToken ct = default);

    /// <summary>Registrado por engano: sai da lista ativa, com o motivo; nada se apaga.</summary>
    Task<Resultado> MarcarEnganoAsync(Guid problemaId, string? motivo, CancellationToken ct = default);

    /// <summary>
    /// A cópia do prontuário para o paciente (LGPD, art. 18; CFM: o paciente tem direito à cópia): tudo o que foi registrado,
    /// em ordem de data. Só quem lê o prontuário gera; a leitura e a trilha (sem conteúdo clínico) gravam no mesmo salvamento.
    /// </summary>
    Task<Resultado<CopiaDoProntuario>> CopiaDoProntuarioAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>A 2ª via de um documento: devolve o conteúdo congelado e conta a via na trilha.</summary>
    Task<Resultado<SegundaVia>> SegundaViaAsync(Guid documentoId, CancellationToken ct = default);

    /// <summary>Cancela o documento com o motivo (só quem emitiu ou a gestão). O papel continua conferível, como cancelado.</summary>
    Task<Resultado> CancelarDocumentoAsync(Guid documentoId, string? motivo, CancellationToken ct = default);
}

/// <summary>As leituras do núcleo clínico.</summary>
public interface IConsultasDoClinico
{
    /// <summary>Alergias e problemas do paciente (ativos primeiro). Vazio para quem não lê o prontuário.</summary>
    Task<IReadOnlyList<AlergiaOuProblemaNaTela>> ProblemasAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>Os itens da receita que batem com alguma alergia ativa do paciente (vazio: nada bate).</summary>
    Task<IReadOnlyList<AlertaDeAlergia>> AlertasDeAlergiaAsync(Guid pacienteId, IReadOnlyList<string> itens, CancellationToken ct = default);

    Task<IReadOnlyList<MedicamentoNaBusca>> BuscarMedicamentosAsync(string? termo, int limite = 10, CancellationToken ct = default);

    /// <summary>Os documentos do paciente na central (o mais novo primeiro). Vazio para quem não lê o prontuário.</summary>
    Task<IReadOnlyList<DocumentoNaCentral>> DocumentosAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>Confere um papel pelo código (aberto, sem dado clínico); nulo se o código não existe.</summary>
    Task<ConferenciaDoDocumento?> ConferirAsync(string? codigo, CancellationToken ct = default);

    /// <summary>Quem leu o prontuário (só a gestão: <see cref="PermissoesDoConsultorio.VerLeiturasDoProntuario"/>).</summary>
    Task<IReadOnlyList<LeituraDoProntuarioNaTela>> LeiturasAsync(FiltroDeLeituras filtro, CancellationToken ct = default);
}

/// <summary>Um atendimento na cópia do prontuário, com a evolução inteira e os adendos.</summary>
/// <param name="Sinais">"PA 120/80 mmHg · FC 72 bpm · T 36,5 °C · Sat 98% · 70 kg"; nulo quando nada foi aferido.</param>
public sealed record AtendimentoNaCopia(DateTimeOffset Em, string Tipo, string Profissional, string? Queixa, string? Sinais, string? Evolucao, string? Cid,
    bool Finalizado, IReadOnlyList<AdendoNaCopia> Adendos);

public sealed record AdendoNaCopia(DateTimeOffset Em, string Autor, string Texto);

/// <summary>Um documento na cópia: receita, atestado, pedido de exame, laudo e os outros, e os anexos (só o nome).</summary>
public sealed record DocumentoNaCopia(DateTimeOffset Em, string Tipo, string Descricao, string Profissional);

/// <summary>A cópia do prontuário inteira, como sai no papel.</summary>
public sealed record CopiaDoProntuario(Guid PacienteId, string Paciente, int? Idade, DateTimeOffset GeradaEm, string GeradaPor,
    IReadOnlyList<string> Alergias, string? MedicamentosEmUso, IReadOnlyList<AtendimentoNaCopia> Atendimentos, IReadOnlyList<DocumentoNaCopia> Documentos);
