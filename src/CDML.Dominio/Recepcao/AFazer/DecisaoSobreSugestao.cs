using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>O que a pessoa decidiu sobre uma sugestão do "A fazer agora" que ela não quis aprovar agora.</summary>
public enum DecisaoDaSugestao
{
    /// <summary>Sai da fila até a data; volta sozinha no dia, se a sugestão ainda valer.</summary>
    Adiada = 1,

    /// <summary>Sai da fila de vez (com o motivo). Volta só se alguém a reabrir.</summary>
    Dispensada = 2,

    /// <summary>Alguém desfez o adiamento ou a dispensa: a sugestão volta para a fila, se ainda valer.</summary>
    Reaberta = 3,
}

/// <summary>
/// O ÚNICO registro do "A fazer agora" (docs/decisoes/acoes-sugeridas.md): as sugestões são calculadas a partir dos dados de
/// sempre (a falta, a vaga, a conta vencida, o retorno), e só o que a pessoa decide sobre uma delas sem aprová-la fica gravado:
/// adiada até tal dia, dispensada com motivo ou reaberta. A sugestão é achada pela <see cref="Chave"/> estável (tipo + alvo:
/// "falta:{agendamento}", "cobrar:{devedor}:{vencimento}"). Só se acrescenta: vale a decisão mais recente de cada chave, e a
/// trilha guarda quem, quando e por quê. Nunca leva dado de saúde: o motivo é administrativo.
/// </summary>
public sealed class DecisaoSobreSugestao
{
    public const int ChaveMaxima = 160;
    public const int MotivoMaximo = 200;

    /// <summary>Até quantos dias à frente se adia (mais que isso é dispensar).</summary>
    public const int DiasMaximosDeAdiamento = 60;

    private DecisaoSobreSugestao()
    {
        Chave = string.Empty;
        PorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public string Chave { get; private set; }

    public DecisaoDaSugestao Decisao { get; private set; }

    /// <summary>Só no adiamento: o dia em que a sugestão volta para a fila.</summary>
    public DateOnly? Ate { get; private set; }

    public string? Motivo { get; private set; }

    public DateTimeOffset Em { get; private set; }

    public Guid? PorUsuarioId { get; private set; }

    public string PorNome { get; private set; }

    /// <summary>A decisão ainda tira a sugestão da fila hoje (dispensada; adiada até depois de hoje).</summary>
    public bool TiraDaFila(DateOnly hoje) => Decisao switch
    {
        DecisaoDaSugestao.Dispensada => true,
        DecisaoDaSugestao.Adiada => Ate is { } ate && ate > hoje,
        _ => false,
    };

    public static DecisaoSobreSugestao Adiar(string chave, DateOnly ate, string? motivo, Autor autor, DateTimeOffset agora, DateOnly hoje)
    {
        var erros = new List<ErroDeCampo>();
        if (ate <= hoje)
        {
            erros.Add(new ErroDeCampo("ate", "Escolha um dia depois de hoje: é nele que a sugestão volta para a fila."));
        }
        else if (ate > hoje.AddDays(DiasMaximosDeAdiamento))
        {
            erros.Add(new ErroDeCampo("ate", $"Adie no máximo {DiasMaximosDeAdiamento} dias. Para tirar de vez, use Dispensar."));
        }

        var m = Limpar(motivo);
        if (m?.Length > MotivoMaximo)
        {
            erros.Add(new ErroDeCampo("motivo", $"O motivo passa de {MotivoMaximo} caracteres: resuma."));
        }

        Lancar(erros);
        return Nova(chave, DecisaoDaSugestao.Adiada, ate, m, autor, agora);
    }

    public static DecisaoSobreSugestao Dispensar(string chave, string? motivo, Autor autor, DateTimeOffset agora)
    {
        var erros = new List<ErroDeCampo>();
        var m = Limpar(motivo);
        if (m is null)
        {
            erros.Add(new ErroDeCampo("motivo", "Diga por que dispensa (já resolvido por telefone, paciente pediu para não ligar…)."));
        }
        else if (m.Length > MotivoMaximo)
        {
            erros.Add(new ErroDeCampo("motivo", $"O motivo passa de {MotivoMaximo} caracteres: resuma."));
        }

        Lancar(erros);
        return Nova(chave, DecisaoDaSugestao.Dispensada, null, m, autor, agora);
    }

    public static DecisaoSobreSugestao Reabrir(string chave, Autor autor, DateTimeOffset agora) => Nova(chave, DecisaoDaSugestao.Reaberta, null, null, autor, agora);

    private static DecisaoSobreSugestao Nova(string chave, DecisaoDaSugestao decisao, DateOnly? ate, string? motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var c = (chave ?? string.Empty).Trim();
        if (c.Length == 0 || c.Length > ChaveMaxima)
        {
            throw new RegraVioladaException("Esta sugestão não foi reconhecida. Recarregue a lista e tente de novo.", "chave");
        }

        return new DecisaoSobreSugestao
        {
            Id = Guid.NewGuid(), Chave = c, Decisao = decisao, Ate = ate, Motivo = motivo, Em = agora, PorUsuarioId = autor.Id, PorNome = autor.Nome,
        };
    }

    private static string? Limpar(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static void Lancar(List<ErroDeCampo> erros)
    {
        if (erros.Count > 0)
        {
            throw new RegrasVioladasException(erros);
        }
    }
}
