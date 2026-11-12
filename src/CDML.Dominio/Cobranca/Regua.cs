namespace CDML.Dominio.Cobranca;

/// <summary>Regra da régua que não foi respeitada. A mensagem é para a pessoa ler na tela.</summary>
public sealed class RegraDaCobrancaException : Exception
{
    public RegraDaCobrancaException()
    {
    }

    public RegraDaCobrancaException(string mensagem)
        : base(mensagem)
    {
    }

    public RegraDaCobrancaException(string mensagem, Exception interna)
        : base(mensagem, interna)
    {
    }
}

/// <summary>
/// A régua de cobrança da clínica: quando falar com quem deve, por onde e com que texto. Uma por
/// instalação. Nasce desligada: nada sai para paciente sem o gestor ligar.
/// </summary>
public sealed class Regua
{
    public const int MenorDia = -15;
    public const int MaiorDia = 180;
    public const int MaiorTolerancia = 15;
    public const int MaiorLimiteSemanal = 5;

    /// <summary>Faixa permitida para o horário de envio, a mais larga que as boas práticas aceitam.</summary>
    public static readonly TimeOnly HorarioMaisCedo = new(8, 0);

    public static readonly TimeOnly HorarioMaisTarde = new(20, 0);

    private readonly List<EtapaDaRegua> _etapas = [];

    private Regua()
    {
        Nome = string.Empty;
    }

    public Regua(Guid id, string nome)
    {
        Id = id;
        Nome = string.IsNullOrWhiteSpace(nome) ? "Régua de cobrança" : nome.Trim();
        InicioDoEnvio = new TimeOnly(9, 0);
        FimDoEnvio = new TimeOnly(18, 0);
        ToleranciaEmDias = 3;
        MaximoPorSemana = 2;
    }

    public Guid Id { get; private set; }

    public string Nome { get; private set; }

    public bool Ligada { get; private set; }

    /// <summary>A partir de que hora a régua pode falar com o paciente.</summary>
    public TimeOnly InicioDoEnvio { get; private set; }

    /// <summary>Até que hora (exclusive) a régua pode falar com o paciente.</summary>
    public TimeOnly FimDoEnvio { get; private set; }

    /// <summary>
    /// Quantos dias uma etapa perdida ainda pode sair (sistema fora do ar, régua recém-ligada).
    /// Passou disso, a etapa é pulada: evita mandar de uma vez a mensagem de 30 dias a quem
    /// acabou de entrar na régua.
    /// </summary>
    public int ToleranciaEmDias { get; private set; }

    /// <summary>
    /// Quantas mensagens um devedor recebe, no máximo, em 7 dias corridos, somando e-mail e WhatsApp.
    /// Padrão 2: insistência que interfere no descanso é abuso (CDC art. 71).
    /// </summary>
    public int MaximoPorSemana { get; private set; }

    public IReadOnlyList<EtapaDaRegua> Etapas => _etapas.OrderBy(e => e.DiasEmRelacaoAoVencimento).ToList();

    /// <summary>A maior antecedência das etapas ligadas: quanto à frente é preciso olhar os vencimentos.</summary>
    public int MaiorAntecedenciaEmDias =>
        Math.Max(0, -_etapas.Where(e => e.Ligada).Select(e => e.DiasEmRelacaoAoVencimento).DefaultIfEmpty(0).Min());

    public bool DentroDoHorario(TimeOnly hora) => hora >= InicioDoEnvio && hora < FimDoEnvio;

    public void Ligar() => Ligada = true;

    public void Desligar() => Ligada = false;

    public void Renomear(string nome)
    {
        if (string.IsNullOrWhiteSpace(nome))
        {
            throw new RegraDaCobrancaException("Dê um nome à régua.");
        }

        Nome = nome.Trim();
    }

    public void DefinirHorario(TimeOnly inicio, TimeOnly fim)
    {
        if (inicio < HorarioMaisCedo || fim > HorarioMaisTarde)
        {
            throw new RegraDaCobrancaException("O horário de envio fica entre 08:00 e 20:00, para não incomodar o paciente fora de hora.");
        }

        if (fim <= inicio)
        {
            throw new RegraDaCobrancaException("O fim do horário de envio precisa ser depois do início.");
        }

        InicioDoEnvio = inicio;
        FimDoEnvio = fim;
    }

    public void DefinirTolerancia(int dias)
    {
        if (dias < 0 || dias > MaiorTolerancia)
        {
            throw new RegraDaCobrancaException($"A tolerância vai de 0 a {MaiorTolerancia} dias.");
        }

        ToleranciaEmDias = dias;
    }

    public void DefinirMaximoPorSemana(int maximo)
    {
        if (maximo < 1 || maximo > MaiorLimiteSemanal)
        {
            throw new RegraDaCobrancaException($"O limite semanal vai de 1 a {MaiorLimiteSemanal} mensagens.");
        }

        MaximoPorSemana = maximo;
    }

    public EtapaDaRegua AdicionarEtapa(Guid id, string nome, int dias, CanalDeCobranca canal, ModeloDeMensagem modelo)
    {
        ValidarDia(dias, ignorar: null);
        var etapa = new EtapaDaRegua(id, Id, nome, dias, canal, modelo);
        _etapas.Add(etapa);
        return etapa;
    }

    public EtapaDaRegua AlterarEtapa(Guid etapaId, string nome, int dias, CanalDeCobranca canal, ModeloDeMensagem modelo)
    {
        var etapa = Etapa(etapaId);
        ValidarDia(dias, ignorar: etapaId);
        etapa.Alterar(nome, dias, canal, modelo);
        return etapa;
    }

    public void LigarEtapa(Guid etapaId, bool ligada) => Etapa(etapaId).DefinirLigada(ligada);

    /// <summary>Tira a etapa da régua. Etapa que já gerou envio não sai (o histórico aponta para ela): desligue-a.</summary>
    public void RemoverEtapa(Guid etapaId, bool jaFoiUsada)
    {
        var etapa = Etapa(etapaId);
        if (jaFoiUsada)
        {
            throw new RegraDaCobrancaException("Esta etapa já gerou envios e fica no histórico. Desligue-a em vez de excluir.");
        }

        _etapas.Remove(etapa);
    }

    public EtapaDaRegua Etapa(Guid etapaId) =>
        _etapas.FirstOrDefault(e => e.Id == etapaId)
        ?? throw new RegraDaCobrancaException("Etapa não encontrada nesta régua. Recarregue a página.");

    private void ValidarDia(int dias, Guid? ignorar)
    {
        if (dias < MenorDia || dias > MaiorDia)
        {
            throw new RegraDaCobrancaException($"A etapa fica entre {-MenorDia} dias antes e {MaiorDia} dias depois do vencimento.");
        }

        if (_etapas.Any(e => e.Id != ignorar && e.DiasEmRelacaoAoVencimento == dias))
        {
            throw new RegraDaCobrancaException("Já existe uma etapa neste dia. Cada dia tem uma etapa só: o paciente recebe no máximo uma mensagem por dia.");
        }
    }
}

/// <summary>Uma etapa da régua: em que dia, relativo ao vencimento, por qual canal e com qual texto.</summary>
public sealed class EtapaDaRegua
{
    private EtapaDaRegua()
    {
        Nome = string.Empty;
        Modelo = null!;
    }

    internal EtapaDaRegua(Guid id, Guid reguaId, string nome, int dias, CanalDeCobranca canal, ModeloDeMensagem modelo)
    {
        Id = id;
        ReguaId = reguaId;
        Ligada = true;
        Nome = string.Empty;
        Modelo = null!;
        Alterar(nome, dias, canal, modelo);
    }

    public Guid Id { get; private set; }

    public Guid ReguaId { get; private set; }

    public string Nome { get; private set; }

    /// <summary>Negativo é antes do vencimento (−3 = três dias antes); 0 é no dia; positivo é depois.</summary>
    public int DiasEmRelacaoAoVencimento { get; private set; }

    public CanalDeCobranca Canal { get; private set; }

    public bool Ligada { get; private set; }

    public ModeloDeMensagem Modelo { get; private set; }

    /// <summary>"3 dias antes", "No dia do vencimento", "5 dias depois".</summary>
    public string Quando => DescreverDia(DiasEmRelacaoAoVencimento);

    public static string DescreverDia(int dias) => dias switch
    {
        0 => "No dia do vencimento",
        -1 => "1 dia antes",
        1 => "1 dia depois",
        < 0 => $"{-dias} dias antes",
        _ => $"{dias} dias depois"
    };

    internal void Alterar(string nome, int dias, CanalDeCobranca canal, ModeloDeMensagem modelo)
    {
        ArgumentNullException.ThrowIfNull(modelo);
        var erros = modelo.Validar();
        if (erros.Count > 0)
        {
            throw new RegraDaCobrancaException(string.Join(" ", erros));
        }

        Nome = string.IsNullOrWhiteSpace(nome) ? DescreverDia(dias) : nome.Trim();
        DiasEmRelacaoAoVencimento = dias;
        Canal = canal;
        Modelo = modelo;
    }

    internal void DefinirLigada(bool ligada) => Ligada = ligada;
}
