using System.Globalization;
using System.Security.Cryptography;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;

namespace CDML.Testes.Financeiro.Apoio;

/// <summary>Relógio parado num dia escolhido pelo teste (10h, horário de Brasília).</summary>
public sealed class RelogioFalso(DateOnly hoje) : IRelogio
{
    public DateOnly Hoje { get; set; } = hoje;

    /// <summary>A hora do dia (10h, salvo quando o teste mede um prazo em minutos).</summary>
    public TimeOnly Hora { get; set; } = new(10, 0);

    public DateTimeOffset Agora => new(Hoje.ToDateTime(Hora), TimeSpan.FromHours(-3));
}

/// <summary>Usuário de teste com as permissões escolhidas (dados fictícios).</summary>
public sealed class UsuarioFalso : IUsuarioAtual
{
    private HashSet<string> _permissoes;

    public UsuarioFalso(string nome, IEnumerable<string> permissoes)
    {
        Id = Guid.NewGuid();
        Nome = nome;
        _permissoes = permissoes.ToHashSet();
    }

    public Guid? Id { get; private set; }

    public string Nome { get; private set; }

    /// <summary>v114 (recusas visíveis): o perfil de acesso, para contar recusas por perfil. Vazio por padrão.</summary>
    public string Perfil { get; set; } = string.Empty;

    public bool Pode(string permissao) => _permissoes.Contains(permissao);

    /// <summary>A mesma pessoa, com uma permissão a mais só durante o ato (a semente de um teste, por exemplo).</summary>
    public async Task ComAsync(string permissao, Func<Task> acao)
    {
        ArgumentNullException.ThrowIfNull(acao);
        var tinha = !_permissoes.Add(permissao);
        try
        {
            await acao();
        }
        finally
        {
            if (!tinha) _permissoes.Remove(permissao);
        }
    }

    /// <summary>Troca quem está logado (mesmo ambiente, outra pessoa).</summary>
    public void Entrar(string nome, IEnumerable<string> permissoes, Guid? id = null)
    {
        Id = id ?? Guid.NewGuid();
        Nome = nome;
        _permissoes = permissoes.ToHashSet();
    }

    /// <summary>Todas as permissões do financeiro e do faturamento (o gestor).</summary>
    public static IReadOnlyList<string> TodasAsPermissoes { get; } =
    [
        .. PermissoesDoFinanceiro.Todas,
        CDML.Aplicacao.Faturamento.PermissoesDoFaturamento.Ver,
        CDML.Aplicacao.Faturamento.PermissoesDoFaturamento.Lancar,
        CDML.Aplicacao.Faturamento.PermissoesDoFaturamento.Baixar,
        CDML.Aplicacao.Faturamento.PermissoesDoFaturamento.Configurar,
        CDML.Aplicacao.Faturamento.PermissoesDoFaturamento.AprovarPerda,
        CDML.Aplicacao.Analise.PermissoesDaAnalise.DefinirMeta,
        CDML.Aplicacao.Integracoes.PermissoesDasIntegracoes.Configurar,
        CDML.Aplicacao.Gestao.PermissoesDaGestao.VerResultado,
        CDML.Aplicacao.Gestao.PermissoesDaGestao.VerProducao,
    ];

    public void EntrarComoGestor() => Entrar("Renata Gestora", TodasAsPermissoes);

    /// <summary>
    /// Um perfil criado pela clínica para quem só fatura (o que era o perfil de partida Faturamento até 15/11/2026, quando
    /// ele se uniu ao Financeiro): lê e recebe no financeiro, opera o próprio caixa, lança e baixa guias. Não paga nem concilia.
    /// </summary>
    public static readonly IReadOnlyList<string> SoFatura =
    [
        PermissoesDoFinanceiro.Ver, PermissoesDoFinanceiro.Receber, PermissoesDoFinanceiro.OperarCaixa, PermissoesDoFinanceiro.EditarCadastros,
        CDML.Aplicacao.Faturamento.PermissoesDoFaturamento.Ver,
        CDML.Aplicacao.Faturamento.PermissoesDoFaturamento.Lancar,
        CDML.Aplicacao.Faturamento.PermissoesDoFaturamento.Baixar,
    ];

    public void EntrarComoQuemSoFatura() => Entrar("Diego Faturamento", SoFatura);

    /// <summary>O perfil de partida Financeiro: o financeiro e o faturamento (um perfil só, decisão do dono, 15/11/2026).</summary>
    public void EntrarComoFinanceiro() => Entrar("Camila Financeiro",
    [
        .. PermissoesDoFinanceiro.SugestaoPorPerfil["Financeiro"],
        CDML.Aplicacao.Faturamento.PermissoesDoFaturamento.Ver,
        CDML.Aplicacao.Faturamento.PermissoesDoFaturamento.Lancar,
        CDML.Aplicacao.Faturamento.PermissoesDoFaturamento.Baixar,
    ]);
}

/// <summary>Dias úteis: segunda a sexta, menos os feriados da lista.</summary>
public sealed class CalendarioFalso : ICalendarioDeDiasUteis
{
    public HashSet<DateOnly> Feriados { get; } = [new(2026, 11, 2), new(2026, 11, 15), new(2026, 11, 20), new(2026, 12, 25), new(2027, 1, 1)];

    public bool EhDiaUtil(DateOnly data) => data.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !Feriados.Contains(data);

    public DateOnly ProximoDiaUtil(DateOnly data)
    {
        while (!EhDiaUtil(data))
        {
            data = data.AddDays(1);
        }

        return data;
    }

    public DateOnly SomarDiasUteis(DateOnly data, int dias)
    {
        for (var i = 0; i < dias; i++)
        {
            data = ProximoDiaUtil(data.AddDays(1));
        }

        return data;
    }

    public IReadOnlyList<Feriado> FeriadosDoAno(int ano) => Feriados.Where(f => f.Year == ano).Select(f => new Feriado(f, "Feriado de teste", true)).ToList();
}

/// <summary>
/// Importador falso: lê um texto simples, uma linha por lançamento, "aaaa-mm-dd;valor;descrição;identificador".
/// Linha que começa com "!" é recusada; "#saldo;valor" informa o saldo final.
/// </summary>
public sealed class ImportadorFalso : IImportadorDeExtrato
{
    public PreviaDeExtrato Ler(Stream arquivo, string nomeDoArquivo, FormatoDeExtrato formato, MapeamentoDePlanilha? mapeamento)
    {
        using var leitor = new StreamReader(arquivo, leaveOpen: true);
        var linhas = new List<LinhaDeExtrato>();
        var recusadas = new List<LinhaRecusada>();
        decimal? saldo = null;
        var numero = 0;
        while (leitor.ReadLine() is { } texto)
        {
            numero++;
            if (string.IsNullOrWhiteSpace(texto))
            {
                continue;
            }

            if (texto.StartsWith('!'))
            {
                recusadas.Add(new LinhaRecusada(numero, texto, "Recusada: sem data"));
                continue;
            }

            var p = texto.Split(';');
            if (p[0] == "#saldo")
            {
                saldo = decimal.Parse(p[1], CultureInfo.InvariantCulture);
                continue;
            }

            linhas.Add(new LinhaDeExtrato(DateOnly.Parse(p[0], CultureInfo.InvariantCulture), decimal.Parse(p[1], CultureInfo.InvariantCulture), p[2], p.Length > 3 && p[3].Length > 0 ? p[3] : null, null, null));
        }

        return new PreviaDeExtrato("Banco Fictício", "0001", "12345-6", linhas.Count > 0 ? linhas.Min(l => l.Data) : null, linhas.Count > 0 ? linhas.Max(l => l.Data) : null, saldo, linhas, recusadas);
    }
}

/// <summary>Armazenamento em memória, com a mesma regra do disco: chave = SHA-256, nunca sobrescreve.</summary>
public sealed class ArmazenamentoEmMemoria : IArmazenamentoDeArquivos
{
    public Dictionary<string, byte[]> Arquivos { get; } = [];

    public async Task<ArquivoGuardado> GuardarAsync(Stream conteudo, string nomeOriginal, string tipoDeConteudo, CancellationToken ct = default)
    {
        using var m = new MemoryStream();
        await conteudo.CopyToAsync(m, ct);
        var bytes = m.ToArray();
        var sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        Arquivos.TryAdd(sha, bytes);
        return new ArquivoGuardado(sha, nomeOriginal, tipoDeConteudo, bytes.Length, sha);
    }

    public Task<Stream?> AbrirAsync(string chave, CancellationToken ct = default) =>
        Task.FromResult<Stream?>(Arquivos.TryGetValue(chave, out var b) ? new MemoryStream(b) : null);
}

/// <summary>Gerador de PIX falso: devolve um texto legível com o que recebeu.</summary>
public sealed class GeradorDePixFalso : IGeradorDePix
{
    public List<CobrancaPix> Gerados { get; } = [];

    public PixGerado Gerar(CobrancaPix cobranca)
    {
        Gerados.Add(cobranca);
        return new PixGerado($"PIX|{cobranca.Chave}|{cobranca.NomeDoRecebedor}|{cobranca.Cidade}|{cobranca.Valor?.ToString("0.00", CultureInfo.InvariantCulture)}|{cobranca.Identificador}", "<svg/>");
    }
}
