namespace CDML.Dominio.Financeiro;

/// <summary>Onde a nota está. "A emitir" não é "emitida": emitida só com o número e o código de verificação do emissor.</summary>
public enum SituacaoDaNfse
{
    AEmitir = 1,
    Emitida = 2,
    Cancelada = 3
}

/// <summary>
/// O que toda NFS-e da clínica leva (cadastro da gerência, nunca código): o item da lista de serviços (LC 116, por exemplo
/// 4.01 medicina), o código de tributação municipal, a alíquota do ISS e a descrição padrão do serviço.
/// </summary>
public sealed class ConfiguracaoDaNfse
{
    public static readonly Guid IdUnico = new("5f0b3a1c-2d4e-4c6f-8a9b-0c1d2e3f4a5b");

    public const int DescricaoMaxima = 500;

    private ConfiguracaoDaNfse()
    {
        ItemDaListaDeServicos = string.Empty;
        Descricao = string.Empty;
        AlteradaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>Item da lista anexa à LC 116/2003 (ex.: "4.01").</summary>
    public string ItemDaListaDeServicos { get; private set; }

    public string? CodigoDeTributacaoMunicipal { get; private set; }

    /// <summary>Alíquota do ISS em %, de 2 a 5 (LC 116, art. 8º-A e art. 8º, II).</summary>
    public decimal AliquotaDoIss { get; private set; }

    /// <summary>A descrição padrão; "{atendimento}" vira o que foi atendido.</summary>
    public string Descricao { get; private set; }

    public DateTimeOffset AlteradaEm { get; private set; }

    public string AlteradaPorNome { get; private set; }

    public static ConfiguracaoDaNfse Definir(ConfiguracaoDaNfse? atual, string item, string? codigoMunicipal, decimal aliquota, string descricao, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var i = item?.Trim() ?? string.Empty;
        if (!System.Text.RegularExpressions.Regex.IsMatch(i, @"^\d{1,2}\.\d{2}$"))
        {
            throw new RegraVioladaException("Informe o item da lista de serviços da LC 116, como 4.01.", "item");
        }

        if (aliquota < 2m || aliquota > 5m || decimal.Round(aliquota, 2) != aliquota)
        {
            throw new RegraVioladaException("A alíquota do ISS vai de 2% a 5% (LC 116), com até duas casas.", "aliquota");
        }

        var d = descricao?.Trim() ?? string.Empty;
        if (d.Length < 5 || d.Length > DescricaoMaxima)
        {
            throw new RegraVioladaException($"Escreva a descrição do serviço (de 5 a {DescricaoMaxima} letras).", "descricao");
        }

        var c = atual ?? new ConfiguracaoDaNfse { Id = IdUnico };
        c.ItemDaListaDeServicos = i;
        c.CodigoDeTributacaoMunicipal = string.IsNullOrWhiteSpace(codigoMunicipal) ? null : codigoMunicipal.Trim();
        c.AliquotaDoIss = aliquota;
        c.Descricao = d;
        c.AlteradaEm = agora;
        c.AlteradaPorNome = autor.Nome;
        return c;
    }

    /// <summary>A discriminação da nota: a descrição padrão com o atendimento no lugar de "{atendimento}".</summary>
    public string Discriminar(string atendimento) =>
        Descricao.Contains("{atendimento}", StringComparison.Ordinal) ? Descricao.Replace("{atendimento}", atendimento, StringComparison.Ordinal) : $"{Descricao} · {atendimento}";

    /// <summary>
    /// A descrição como a tela mostra: sem a marca "{atendimento}" das configurações antigas (dono, 27/11: nenhuma
    /// chave em tela). Sem a marca, a nota acrescenta o atendimento no fim (<see cref="Discriminar"/>).
    /// </summary>
    public static string ParaATela(string? descricao) =>
        (descricao ?? string.Empty).Replace("{atendimento}", string.Empty, StringComparison.Ordinal).Trim().TrimEnd(':', '·', '-', ',').Trim();

    /// <summary>O ISS da nota: valor × alíquota, em duas casas, metade para cima.</summary>
    public decimal IssDe(decimal valor) => Math.Round(valor * AliquotaDoIss / 100m, 2, MidpointRounding.AwayFromZero);
}

/// <summary>
/// A NFS-e de um recebimento do particular. Nasce "a emitir" com o tomador (quem pagou, com CPF), o valor e a discriminação
/// congelados; vira "emitida" com o número e o código de verificação do emissor nacional; cancela com motivo. Não se apaga.
/// Um recebimento tem uma nota só (índice único no movimento).
/// </summary>
public sealed class NotaFiscalDeServico
{
    public const int MotivoMaximo = 300;

    private NotaFiscalDeServico()
    {
        Tomador = string.Empty;
        Discriminacao = string.Empty;
        ItemDaListaDeServicos = string.Empty;
        CriadaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>O recebimento que a nota documenta.</summary>
    public Guid MovimentoId { get; private set; }

    public Guid TomadorId { get; private set; }

    public string Tomador { get; private set; }

    public string? CpfDoTomador { get; private set; }

    public DateOnly DataDoServico { get; private set; }

    public decimal Valor { get; private set; }

    public string Discriminacao { get; private set; }

    public string ItemDaListaDeServicos { get; private set; }

    public decimal AliquotaDoIss { get; private set; }

    public decimal Iss { get; private set; }

    public SituacaoDaNfse Situacao { get; private set; }

    public string? Numero { get; private set; }

    public string? CodigoDeVerificacao { get; private set; }

    public DateTimeOffset? EmitidaEm { get; private set; }

    public string? EmitidaPorNome { get; private set; }

    public DateTimeOffset? CanceladaEm { get; private set; }

    public string? CanceladaPorNome { get; private set; }

    public string? MotivoDoCancelamento { get; private set; }

    public DateTimeOffset CriadaEm { get; private set; }

    public string CriadaPorNome { get; private set; }

    public static NotaFiscalDeServico AEmitir(Guid movimentoId, Guid tomadorId, string tomador, string? cpf, DateOnly data, decimal valor, string atendimento, ConfiguracaoDaNfse config,
        Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(autor);
        if (valor <= 0) throw new RegraVioladaException("Nota só de valor maior que zero.", "valor");
        return new NotaFiscalDeServico
        {
            Id = Guid.NewGuid(), MovimentoId = movimentoId, TomadorId = tomadorId, Tomador = tomador, CpfDoTomador = cpf, DataDoServico = data, Valor = valor,
            Discriminacao = config.Discriminar(atendimento), ItemDaListaDeServicos = config.ItemDaListaDeServicos, AliquotaDoIss = config.AliquotaDoIss, Iss = config.IssDe(valor),
            Situacao = SituacaoDaNfse.AEmitir, CriadaEm = agora, CriadaPorNome = autor.Nome,
        };
    }

    /// <summary>Emitida no emissor nacional: o número e o código de verificação que ele devolveu.</summary>
    public void RegistrarEmissao(string? numero, string? codigoDeVerificacao, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Situacao != SituacaoDaNfse.AEmitir) throw new RegraVioladaException(Situacao == SituacaoDaNfse.Emitida ? "Esta nota já foi emitida." : "Esta nota foi cancelada.", "nota");
        var n = numero?.Trim() ?? string.Empty;
        if (n.Length == 0 || n.Length > 20 || !n.All(char.IsDigit)) throw new RegraVioladaException("Informe o número da NFS-e que o emissor devolveu (só algarismos).", "numero");
        var c = codigoDeVerificacao?.Trim() ?? string.Empty;
        if (c.Length < 4 || c.Length > 60) throw new RegraVioladaException("Informe o código de verificação da NFS-e.", "codigo");
        Numero = n;
        CodigoDeVerificacao = c;
        EmitidaEm = agora;
        EmitidaPorNome = autor.Nome;
        Situacao = SituacaoDaNfse.Emitida;
    }

    /// <summary>Cancela com motivo. A emitida precisa ser cancelada também no emissor: a tela diz isso.</summary>
    public void Cancelar(string? motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Situacao == SituacaoDaNfse.Cancelada) throw new RegraVioladaException("Esta nota já foi cancelada.", "nota");
        var m = motivo?.Trim() ?? string.Empty;
        if (m.Length < 3 || m.Length > MotivoMaximo) throw new RegraVioladaException($"Escreva o motivo (de 3 a {MotivoMaximo} letras).", "motivo");
        MotivoDoCancelamento = m;
        CanceladaEm = agora;
        CanceladaPorNome = autor.Nome;
        Situacao = SituacaoDaNfse.Cancelada;
    }
}
