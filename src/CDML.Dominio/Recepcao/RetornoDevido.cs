using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>De onde veio o retorno que o paciente deve marcar.</summary>
public enum OrigemDoRetorno
{
    /// <summary>A consulta dá direito a retorno em N dias (o prazo é do cadastro: <see cref="PrazoDeRetorno"/>).</summary>
    DireitoDeRetorno = 1,

    /// <summary>O profissional quer ver o paciente de novo em X dias (pela Minha agenda).</summary>
    PedidoDoProfissional = 2,

    /// <summary>O profissional encaminhou o paciente a outro profissional ou especialidade da clínica.</summary>
    Encaminhamento = 3,
}

public enum SituacaoDoRetorno
{
    /// <summary>Ainda devido. "Marcado" não se grava: é lido da agenda (se o horário for cancelado, volta a ser devido).</summary>
    Aberto = 1,
    Dispensado = 2,
}

/// <summary>Como a recepção vê o retorno hoje (calculado, nunca gravado).</summary>
public enum EstadoDoRetorno
{
    Marcado = 1,
    NoPrazo = 2,
    Vencendo = 3,
    Vencido = 4,
    Dispensado = 5,
}

/// <summary>
/// Um retorno que o paciente deve marcar e ainda não marcou: a consulta que dá direito a retorno (o prazo vem do cadastro da
/// clínica, por tipo de atendimento e convênio), o retorno pedido pelo profissional ("quero ver em 30 dias") ou o encaminhamento
/// a outro profissional ou especialidade da clínica. A recepção agenda (o formulário vem preenchido), registra a tentativa de
/// contato ou dispensa com motivo. "Marcado" é lido da agenda: o retorno com horário marcado sai da lista sozinho e volta se o
/// horário for cancelado. A orientação é administrativa (trazer exames, jejum), nunca diagnóstico. Nada se apaga.
/// 07/12/2026 (dono): o pedido do profissional e o encaminhamento saíram das telas; só o direito de retorno nasce e é lido. Os
/// pedidos antigos ficam no banco, sem tela.
/// </summary>
public sealed class RetornoDevido
{
    public const int OrientacaoMaxima = 200;
    public const int MotivoMaximo = 200;
    public const int DiasMaximos = 365;

    /// <summary>No pedido do profissional, a folga depois da data alvo antes de o retorno vencer.</summary>
    public const int FolgaDoPedido = 7;

    private RetornoDevido()
    {
        CriadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid PacienteId { get; private set; }

    /// <summary>Com quem o paciente deve voltar (nulo no encaminhamento só para a especialidade).</summary>
    public Guid? ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid de, Guid para)
    {
        if (ProfissionalId == de) ProfissionalId = para;
        if (PedidoPorProfissionalId == de) PedidoPorProfissionalId = para;
    }

    /// <summary>No encaminhamento sem profissional escolhido: a especialidade (qualquer profissional dela serve).</summary>
    public string? Especialidade { get; private set; }

    /// <summary>A especialidade foi renomeada no cadastro da clínica: passa a guardar o nome novo (no mesmo salvamento da renomeação).</summary>
    public void RenomearEspecialidade(string novoNome) => Especialidade = novoNome;

    /// <summary>Quem atendeu ou pediu (o profissional de origem).</summary>
    public Guid? PedidoPorProfissionalId { get; private set; }

    public Guid? AgendamentoDeOrigemId { get; private set; }

    public OrigemDoRetorno Origem { get; private set; }

    public DateOnly DataDeOrigem { get; private set; }

    /// <summary>A partir de quando marcar (no pedido "em 30 dias", a data alvo; no direito de retorno, o dia seguinte).</summary>
    public DateOnly APartirDe { get; private set; }

    /// <summary>Até quando: depois disso, vencido (no direito de retorno, a consulta volta a ser cobrada).</summary>
    public DateOnly Prazo { get; private set; }

    public string? Orientacao { get; private set; }

    public SituacaoDoRetorno Situacao { get; private set; }

    public int Tentativas { get; private set; }

    public DateTimeOffset? UltimoContatoEm { get; private set; }

    public string? UltimoContatoResumo { get; private set; }

    public DateTimeOffset? DispensadoEm { get; private set; }

    public string? DispensadoPorNome { get; private set; }

    public string? MotivoDaDispensa { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public string CriadoPorNome { get; private set; }

    /// <summary>A consulta atendida dá direito a retorno em <paramref name="dias"/> dias (do cadastro). Zero: não dá.</summary>
    public static RetornoDevido? DoDireito(Agendamento atendido, int dias, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(atendido);
        ArgumentNullException.ThrowIfNull(autor);
        if (dias <= 0)
        {
            return null;
        }

        return new RetornoDevido
        {
            Id = Guid.NewGuid(), PacienteId = atendido.PacienteId, ProfissionalId = atendido.ProfissionalId, PedidoPorProfissionalId = atendido.ProfissionalId,
            AgendamentoDeOrigemId = atendido.Id, Origem = OrigemDoRetorno.DireitoDeRetorno, DataDeOrigem = atendido.Data, APartirDe = atendido.Data.AddDays(1),
            Prazo = atendido.Data.AddDays(Math.Min(dias, DiasMaximos)), Situacao = SituacaoDoRetorno.Aberto, CriadoEm = agora, CriadoPorNome = autor.Nome,
        };
    }

    /// <summary>
    /// O profissional pede para ver o paciente de novo (com ele mesmo) ou encaminha (a outro profissional ou especialidade), em
    /// <paramref name="emDias"/> dias a partir de hoje.
    /// </summary>
    public static RetornoDevido Pedir(Guid pacienteId, Guid pedidoPor, Guid? comProfissional, string? especialidade, int emDias, string? orientacao,
        Guid? agendamentoDeOrigem, DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (emDias is < 1 or > DiasMaximos)
        {
            throw new RegraVioladaException($"Diga em quantos dias o paciente deve voltar (de 1 a {DiasMaximos}).", "dias");
        }

        var esp = string.IsNullOrWhiteSpace(especialidade) ? null : especialidade.Trim();
        var com = comProfissional ?? (esp is null ? pedidoPor : null);
        var o = string.IsNullOrWhiteSpace(orientacao) ? null : orientacao.Trim();
        if (o?.Length > OrientacaoMaxima)
        {
            throw new RegraVioladaException($"A orientação passa de {OrientacaoMaxima} caracteres: resuma (e nunca escreva diagnóstico aqui).", "orientacao");
        }

        var alvo = hoje.AddDays(emDias);
        return new RetornoDevido
        {
            Id = Guid.NewGuid(), PacienteId = pacienteId, ProfissionalId = com, Especialidade = com is null ? esp : null, PedidoPorProfissionalId = pedidoPor,
            AgendamentoDeOrigemId = agendamentoDeOrigem, Origem = com == pedidoPor ? OrigemDoRetorno.PedidoDoProfissional : OrigemDoRetorno.Encaminhamento,
            DataDeOrigem = hoje, APartirDe = alvo.AddDays(-Math.Min(FolgaDoPedido, emDias - 1)), Prazo = alvo.AddDays(FolgaDoPedido), Orientacao = o,
            Situacao = SituacaoDoRetorno.Aberto, CriadoEm = agora, CriadoPorNome = autor.Nome,
        };
    }

    /// <summary>A recepção tentou falar com o paciente para marcar (o contato também vai para a ficha).</summary>
    public void RegistrarContato(string resumo, DateTimeOffset agora)
    {
        if (Situacao != SituacaoDoRetorno.Aberto)
        {
            throw new RegraVioladaException("Este retorno já foi dispensado.", "situacao");
        }

        Tentativas++;
        UltimoContatoEm = agora;
        UltimoContatoResumo = resumo;
    }

    public void Dispensar(string? motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Situacao != SituacaoDoRetorno.Aberto)
        {
            throw new RegraVioladaException("Este retorno já foi dispensado.", "situacao");
        }

        var m = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim();
        if (m is null)
        {
            throw new RegraVioladaException("Diga o motivo (por exemplo: o paciente não quer voltar, mudou de cidade, já voltou por outro profissional).", "motivo");
        }

        if (m.Length > MotivoMaximo)
        {
            throw new RegraVioladaException($"O motivo passa de {MotivoMaximo} caracteres.", "motivo");
        }

        Situacao = SituacaoDoRetorno.Dispensado;
        DispensadoEm = agora;
        DispensadoPorNome = autor.Nome;
        MotivoDaDispensa = m;
    }

    /// <summary>Só pela mescla de cadastros duplicados.</summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;
}

/// <summary>
/// O prazo de retorno do cadastro da clínica: o tipo de atendimento dá direito a retorno em N dias, para um convênio ou para
/// todos (convênio nulo, inclusive o particular). Zero dias: aquele convênio não dá retorno. Convênio é dado, não código.
/// </summary>
public sealed class PrazoDeRetorno
{
    private PrazoDeRetorno()
    {
        DefinidoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid TipoDeAtendimentoId { get; private set; }

    /// <summary>Nulo: vale para quem não tem prazo próprio (os demais convênios e o particular).</summary>
    public Guid? ConvenioId { get; private set; }

    public int Dias { get; private set; }

    public bool Ativo { get; private set; }

    public DateTimeOffset DefinidoEm { get; private set; }

    public string DefinidoPorNome { get; private set; }

    public DateTimeOffset? DesativadoEm { get; private set; }

    public string? DesativadoPorNome { get; private set; }

    public static PrazoDeRetorno Definir(Guid tipoDeAtendimentoId, Guid? convenioId, int dias, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (dias is < 0 or > RetornoDevido.DiasMaximos)
        {
            throw new RegraVioladaException($"O prazo vai de 0 (não dá retorno) a {RetornoDevido.DiasMaximos} dias.", "dias");
        }

        return new PrazoDeRetorno
        {
            Id = Guid.NewGuid(), TipoDeAtendimentoId = tipoDeAtendimentoId, ConvenioId = convenioId, Dias = dias, Ativo = true, DefinidoEm = agora, DefinidoPorNome = autor.Nome,
        };
    }

    /// <summary>Sai de uso (um novo prazo para o mesmo tipo e convênio desativa o anterior; nada se apaga).</summary>
    public void Desativar(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        Ativo = false;
        DesativadoEm = agora;
        DesativadoPorNome = autor.Nome;
    }
}

/// <summary>O que vale para os retornos num lugar só: o prazo do cadastro, se o horário marcado cumpre o retorno e o estado.</summary>
public static class RegrasDoRetorno
{
    /// <summary>A janela em que o retorno aparece como "vencendo".</summary>
    public const int DiasParaVencer = 7;

    /// <summary>O prazo para o tipo e o convênio: o do convênio vence o geral; sem nenhum, nulo (não gera retorno).</summary>
    public static int? Dias(IEnumerable<PrazoDeRetorno> prazos, Guid? tipoDeAtendimentoId, Guid? convenioId)
    {
        ArgumentNullException.ThrowIfNull(prazos);
        if (tipoDeAtendimentoId is null)
        {
            return null;
        }

        var doTipo = prazos.Where(p => p.Ativo && p.TipoDeAtendimentoId == tipoDeAtendimentoId).ToList();
        return (convenioId is null ? null : doTipo.FirstOrDefault(p => p.ConvenioId == convenioId))?.Dias
            ?? doTipo.FirstOrDefault(p => p.ConvenioId is null)?.Dias;
    }

    /// <summary>
    /// O horário marcado cumpre o retorno: o mesmo paciente, com o profissional pedido (sem profissional, qualquer um: v95, a especialidade
    /// do pedido antigo não filtra), depois da origem, e não cancelado nem perdido por falta.
    /// </summary>
    public static bool Cumpre(RetornoDevido r, Agendamento a)
    {
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(a);
        if (a.PacienteId != r.PacienteId || a.Id == r.AgendamentoDeOrigemId || a.Data <= r.DataDeOrigem
            || a.Situacao is SituacaoDoAgendamento.Cancelado or SituacaoDoAgendamento.Faltou)
        {
            return false;
        }

        return r.ProfissionalId is not { } p || a.ProfissionalId == p;
    }

    public static EstadoDoRetorno Estado(RetornoDevido r, bool marcado, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(r);
        if (r.Situacao == SituacaoDoRetorno.Dispensado) return EstadoDoRetorno.Dispensado;
        if (marcado) return EstadoDoRetorno.Marcado;
        if (hoje > r.Prazo) return EstadoDoRetorno.Vencido;
        return r.Prazo.DayNumber - hoje.DayNumber <= DiasParaVencer ? EstadoDoRetorno.Vencendo : EstadoDoRetorno.NoPrazo;
    }

    /// <summary>O dia em que o formulário de agendar já abre: a partir de quando, nunca antes de hoje.</summary>
    public static DateOnly DiaParaAgendar(RetornoDevido r, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(r);
        return r.APartirDe < hoje ? hoje : r.APartirDe;
    }

    public static string Rotulo(OrigemDoRetorno o) => o switch
    {
        OrigemDoRetorno.DireitoDeRetorno => "Direito a retorno",
        OrigemDoRetorno.PedidoDoProfissional => "Pedido do profissional",
        _ => "Encaminhamento",
    };

    public static string Rotulo(EstadoDoRetorno e) => e switch
    {
        EstadoDoRetorno.Marcado => "Marcado",
        EstadoDoRetorno.NoPrazo => "No prazo",
        EstadoDoRetorno.Vencendo => "Vencendo",
        EstadoDoRetorno.Vencido => "Prazo vencido",
        _ => "Dispensado",
    };
}
