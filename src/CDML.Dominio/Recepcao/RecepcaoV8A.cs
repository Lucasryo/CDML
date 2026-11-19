using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

// Recepção v8, parte A: o orçamento do particular e a foto do paciente. A senha por ordem de chegada SAIU (dono, rodada v13,
// 19/11/2026): a tabela SenhasDeChegada fica no banco, sem uso, com o que já foi gravado; nenhuma tela, serviço ou regra a usa.

public enum SituacaoDaSenha
{
    Aguardando = 1,
    Chamada = 2,
    Atendida = 3,
    Desistiu = 4,
}

/// <summary>
/// A senha por ordem de chegada, que SAIU do sistema (rodada v13). Fica só o registro do que já foi gravado, para a tabela
/// continuar mapeada sem migração; não há regra nem tela que crie, chame ou mostre senha.
/// </summary>
public sealed class SenhaDeChegada
{
    public const int NomeMaximo = 120;
    public const int SalaMaxima = 60;

    private SenhaDeChegada()
    {
        Nome = string.Empty;
        EmitidaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public DateOnly Data { get; private set; }

    /// <summary>O número do dia, a partir de 1 (impresso com três dígitos: 012).</summary>
    public int Numero { get; private set; }

    public string Nome { get; private set; }

    /// <summary>O paciente cadastrado, quando já tem cadastro (nulo: ainda vai cadastrar).</summary>
    public Guid? PacienteId { get; private set; }

    public bool Preferencial { get; private set; }

    public SituacaoDaSenha Situacao { get; private set; }

    public DateTimeOffset EmitidaEm { get; private set; }

    public string EmitidaPorNome { get; private set; }

    public DateTimeOffset? ChamadaEm { get; private set; }

    public string? Sala { get; private set; }

    public int Chamadas { get; private set; }

    public DateTimeOffset? EncerradaEm { get; private set; }
}

public enum SituacaoDoOrcamento
{
    Aberto = 1,

    /// <summary>Virou horário na agenda (e a cobrança vai ao balcão com o horário).</summary>
    Convertido = 2,

    Recusado = 3,
}

/// <summary>Um item do orçamento: o que está na Tabela do particular (descrição e valor do dia) e a quantidade.</summary>
public sealed class ItemDoOrcamento
{
    public const int DescricaoMaxima = 150;

    private ItemDoOrcamento()
    {
        Descricao = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid OrcamentoId { get; private set; }

    public Guid? PrecoId { get; private set; }

    public string Descricao { get; private set; }

    public int Quantidade { get; private set; }

    public decimal ValorUnitario { get; private set; }

    public decimal Total => Math.Round(ValorUnitario * Quantidade, 2, MidpointRounding.AwayFromZero);

    internal static ItemDoOrcamento Novo(Guid orcamentoId, Guid? precoId, string descricao, int quantidade, decimal valor) => new()
    {
        Id = Guid.NewGuid(), OrcamentoId = orcamentoId, PrecoId = precoId, Descricao = descricao, Quantidade = quantidade, ValorUnitario = valor,
    };
}

/// <summary>Um item informado na tela (a descrição e o valor vêm da Tabela do particular; a recepção escolhe e diz a quantidade).</summary>
public sealed record ItemInformado(Guid? PrecoId, string? Descricao, int Quantidade, decimal Valor);

/// <summary>
/// O orçamento do particular: os itens da tabela do dia, o desconto (em reais), a validade e o total. Aberto até converter (vira
/// horário na agenda) ou ser recusado; vencido é aberto com a validade passada. Dinheiro em decimal, duas casas.
/// </summary>
public sealed class OrcamentoDoParticular
{
    public const int NomeMaximo = 200;
    public const int ObservacaoMaxima = 500;
    public const int ValidadeMaximaEmDias = 90;

    private readonly List<ItemDoOrcamento> _itens = [];

    private OrcamentoDoParticular()
    {
        Nome = string.Empty;
        CriadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public int Numero { get; private set; }

    public Guid? PacienteId { get; private set; }

    public string Nome { get; private set; }

    public string? Telefone { get; private set; }

    public IReadOnlyList<ItemDoOrcamento> Itens => _itens;

    public decimal Desconto { get; private set; }

    public DateOnly ValidoAte { get; private set; }

    public string? Observacao { get; private set; }

    public SituacaoDoOrcamento Situacao { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public string CriadoPorNome { get; private set; }

    public Guid? AgendamentoId { get; private set; }

    public DateTimeOffset? ConvertidoEm { get; private set; }

    /// <summary>Virou pacote de sessões (em vez de horário na agenda): o pacote vendido a partir deste orçamento.</summary>
    public Guid? PacoteId { get; private set; }

    public decimal Subtotal => _itens.Sum(i => i.Total);

    public decimal Total => Math.Max(0, Subtotal - Desconto);

    public bool Vencido(DateOnly hoje) => Situacao == SituacaoDoOrcamento.Aberto && ValidoAte < hoje;

    public static OrcamentoDoParticular Criar(int numero, Guid? pacienteId, string? nome, string? telefone, IReadOnlyList<ItemInformado> itens, decimal desconto,
        DateOnly validoAte, string? observacao, DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(itens);
        ArgumentNullException.ThrowIfNull(autor);
        var limpo = nome?.Trim();
        if (string.IsNullOrEmpty(limpo)) throw new RegraVioladaException("Para quem é o orçamento? Escolha o paciente ou escreva o nome.", "nome");
        if (limpo.Length > NomeMaximo) throw new RegraVioladaException($"O nome passa de {NomeMaximo} caracteres.", "nome");
        if (itens.Count == 0) throw new RegraVioladaException("Inclua ao menos um item da Tabela do particular.", "itens");
        if (itens.Any(i => i.Quantidade is < 1 or > 99)) throw new RegraVioladaException("A quantidade de cada item vai de 1 a 99.", "itens");
        if (itens.Any(i => i.Valor <= 0 || decimal.Round(i.Valor, 2) != i.Valor)) throw new RegraVioladaException("Cada item precisa de valor maior que zero, com duas casas.", "itens");
        if (itens.Any(i => string.IsNullOrWhiteSpace(i.Descricao) || i.Descricao.Trim().Length > ItemDoOrcamento.DescricaoMaxima))
        {
            throw new RegraVioladaException("Cada item precisa da descrição (até 150 caracteres).", "itens");
        }

        if (desconto < 0 || decimal.Round(desconto, 2) != desconto) throw new RegraVioladaException("O desconto é em reais, zero ou mais, com duas casas.", "desconto");
        if (validoAte < hoje) throw new RegraVioladaException("A validade não pode ser antes de hoje.", "validade");
        if (validoAte > hoje.AddDays(ValidadeMaximaEmDias)) throw new RegraVioladaException($"A validade vai até {ValidadeMaximaEmDias} dias.", "validade");
        if (observacao?.Trim().Length > ObservacaoMaxima) throw new RegraVioladaException($"A observação passa de {ObservacaoMaxima} caracteres.", "observacao");

        var o = new OrcamentoDoParticular
        {
            Id = Guid.NewGuid(), Numero = numero, PacienteId = pacienteId, Nome = limpo, Telefone = string.IsNullOrWhiteSpace(telefone) ? null : telefone.Trim(),
            ValidoAte = validoAte, Observacao = string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim(), Situacao = SituacaoDoOrcamento.Aberto,
            CriadoEm = agora, CriadoPorNome = autor.Nome,
        };
        foreach (var i in itens) o._itens.Add(ItemDoOrcamento.Novo(o.Id, i.PrecoId, i.Descricao!.Trim(), i.Quantidade, i.Valor));
        if (desconto > o.Subtotal) throw new RegraVioladaException("O desconto não pode passar do subtotal.", "desconto");
        o.Desconto = desconto;
        return o;
    }

    /// <summary>Virou horário na agenda: o orçamento fica ligado ao agendamento e não muda mais.</summary>
    public void Converter(Guid agendamentoId, DateOnly hoje, DateTimeOffset agora)
    {
        if (Situacao != SituacaoDoOrcamento.Aberto) throw new RegraVioladaException("Este orçamento já foi convertido ou recusado.", "orcamento");
        if (Vencido(hoje)) throw new RegraVioladaException($"O orçamento venceu em {ValidoAte:dd/MM/yyyy}: faça um novo com os preços de hoje.", "orcamento");
        AgendamentoId = agendamentoId;
        ConvertidoEm = agora;
        Situacao = SituacaoDoOrcamento.Convertido;
    }

    /// <summary>Virou pacote de sessões: o orçamento fica ligado ao pacote vendido e não muda mais. Precisa do paciente cadastrado.</summary>
    public void ConverterEmPacote(Guid pacoteId, DateOnly hoje, DateTimeOffset agora)
    {
        if (Situacao != SituacaoDoOrcamento.Aberto) throw new RegraVioladaException("Este orçamento já foi convertido ou recusado.", "orcamento");
        if (Vencido(hoje)) throw new RegraVioladaException($"O orçamento venceu em {ValidoAte:dd/MM/yyyy}: faça um novo com os preços de hoje.", "orcamento");
        if (PacienteId is null) throw new RegraVioladaException("Cadastre o paciente antes de converter o orçamento em pacote.", "paciente");
        PacoteId = pacoteId;
        ConvertidoEm = agora;
        Situacao = SituacaoDoOrcamento.Convertido;
    }

    public void Recusar()
    {
        if (Situacao != SituacaoDoOrcamento.Aberto) throw new RegraVioladaException("Este orçamento já foi convertido ou recusado.", "orcamento");
        Situacao = SituacaoDoOrcamento.Recusado;
    }
}

/// <summary>A foto do paciente, tirada pela webcam do balcão (no navegador, sem serviço externo). Uma por paciente: a nova substitui.</summary>
public sealed class FotoDoPaciente
{
    /// <summary>Uma foto de rosto em JPEG cabe com folga: acima disso a câmera mandou coisa demais.</summary>
    public const int TamanhoMaximo = 512 * 1024;

    private FotoDoPaciente()
    {
        Conteudo = [];
        TipoDeConteudo = string.Empty;
        TiradaPorNome = string.Empty;
    }

    public Guid PacienteId { get; private set; }

    public byte[] Conteudo { get; private set; }

    public string TipoDeConteudo { get; private set; }

    public DateTimeOffset TiradaEm { get; private set; }

    public string TiradaPorNome { get; private set; }

    public static FotoDoPaciente Nova(Guid pacienteId, byte[]? conteudo, string? tipo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var foto = new FotoDoPaciente { PacienteId = pacienteId, TiradaEm = agora, TiradaPorNome = autor.Nome };
        foto.Trocar(conteudo, tipo, autor, agora);
        return foto;
    }

    public void Trocar(byte[]? conteudo, string? tipo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (conteudo is not { Length: > 0 }) throw new RegraVioladaException("A câmera não mandou a foto: tente de novo.", "foto");
        if (conteudo.Length > TamanhoMaximo) throw new RegraVioladaException("A foto passa de 512 KB: tire de novo.", "foto");
        if (tipo is not ("image/jpeg" or "image/png" or "image/webp")) throw new RegraVioladaException("A foto precisa ser JPEG, PNG ou WebP.", "foto");
        Conteudo = conteudo;
        TipoDeConteudo = tipo;
        TiradaEm = agora;
        TiradaPorNome = autor.Nome;
    }
}
