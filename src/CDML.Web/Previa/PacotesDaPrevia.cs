using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Design;

namespace CDML.Web.Previa;

/// <summary>O estado dos pacotes da prévia (dados fictícios, em memória, um por instalação da prévia).</summary>
public sealed class BancoDosPacotesDaPrevia
{
    public object Trava { get; } = new();

    public List<PacoteNoCatalogo> Catalogo { get; } =
    [
        new(Guid.Parse("6a1f0d2c-0000-4000-8000-000000000001"), "Fisioterapia · 10 sessões", TipoDeAgendamento.Consulta, null, 10, 900m, 180, true),
        new(Guid.Parse("6a1f0d2c-0000-4000-8000-000000000002"), "Retornos · 4 sessões", TipoDeAgendamento.Retorno, null, 4, 520m, 120, true),
        new(Guid.Parse("6a1f0d2c-0000-4000-8000-000000000003"), "Acupuntura · 8 sessões", TipoDeAgendamento.Consulta, null, 8, 640m, 120, true),
    ];

    /// <summary>Pacotes vendidos por paciente; cada paciente da prévia já nasce com um pacote em uso (4 de 10), para a tela não abrir vazia.</summary>
    public Dictionary<Guid, List<PacoteDoPacienteNaTela>> PorPaciente { get; } = [];
}

/// <summary>Pacotes da prévia: as mesmas regras de forma (sessões, parcelas, motivo), sem banco.</summary>
public sealed class PacotesDaPrevia(BancoDosPacotesDaPrevia b, IRelogio relogio) : IPacotesNaTela
{
    public Task<IReadOnlyList<PacoteNoCatalogo>> CatalogoAsync(bool soAtivos = true, CancellationToken ct = default)
    {
        lock (b.Trava) return Task.FromResult<IReadOnlyList<PacoteNoCatalogo>>(b.Catalogo.Where(c => !soAtivos || c.Ativo).OrderBy(c => c.Nome, StringComparer.Ordinal).ToList());
    }

    public Task<ResultadoDaAcao> IncluirNoCatalogoAsync(NovoPacoteDoCatalogo pacote, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pacote);
        var p = pacote;
        var erros = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(p.Nome)) erros["nome"] = "Dê um nome ao pacote.";
        if (p.Sessoes is < 2 or > PacoteDoCatalogo.SessoesMaximas) erros["sessoes"] = $"Um pacote tem de 2 a {PacoteDoCatalogo.SessoesMaximas} sessões.";
        if (p.Preco <= 0) erros["preco"] = "Informe o preço do pacote (maior que zero).";
        if (p.ValidadeEmDias is < 1 or > PacoteDoCatalogo.ValidadeMaximaEmDias) erros["validade"] = $"A validade vai de 1 a {PacoteDoCatalogo.ValidadeMaximaEmDias} dias.";
        if (erros.Count > 0) return Task.FromResult(ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", erros));
        var id = Guid.NewGuid();
        lock (b.Trava) b.Catalogo.Add(new PacoteNoCatalogo(id, p.Nome.Trim(), p.Tipo, p.CodigoDoProcedimento, p.Sessoes, p.Preco, p.ValidadeEmDias, true));
        return Task.FromResult(ResultadoDaAcao.Feito("Pacote incluído no catálogo.", id));
    }

    public Task<ResultadoDaAcao> EncerrarNoCatalogoAsync(Guid catalogoId, CancellationToken ct = default)
    {
        lock (b.Trava)
        {
            var i = b.Catalogo.FindIndex(c => c.Id == catalogoId);
            if (i < 0) return Task.FromResult(ResultadoDaAcao.Recusado("Pacote não encontrado no catálogo."));
            b.Catalogo[i] = b.Catalogo[i] with { Ativo = false };
        }

        return Task.FromResult(ResultadoDaAcao.Feito("O pacote saiu do catálogo. O que já foi vendido continua valendo.", catalogoId));
    }

    public Task<ResultadoDaAcao> VenderAsync(VendaDePacote venda, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(venda);
        if (venda.Parcelas is < 1 or > 12) return Task.FromResult(ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { ["parcelas"] = "Escolha de 1 a 12 parcelas." }));
        lock (b.Trava)
        {
            var c = b.Catalogo.FirstOrDefault(x => x.Id == venda.CatalogoId && x.Ativo);
            if (c is null) return Task.FromResult(ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { ["pacote"] = "Escolha um pacote do catálogo." }));
            // "Receber agora": as mesmas recusas do motor (o PIX pede a conferência); recebe a primeira parcela.
            if (venda.Recebimento is { Forma: CDML.Dominio.Recepcao.FormaNoBalcao.Pix, PixConferido: false })
                return Task.FromResult(ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { ["pixConferido"] = "Confira que o PIX foi pago (no celular do paciente ou no aplicativo do banco) e marque a confirmação." }));
            var primeira = CDML.Dominio.Financeiro.Dinheiro.Dividir(c.Preco, venda.Parcelas)[0];
            var aPagar = venda.Recebimento is null ? c.Preco : c.Preco - primeira;
            var id = Guid.NewGuid();
            Lista(venda.PacienteId).Insert(0, new PacoteDoPacienteNaTela(id, c.Nome, 0, c.Sessoes, SituacaoDoPacote.Ativo, relogio.Hoje.AddDays(c.ValidadeEmDias), c.Preco, aPagar, Guid.NewGuid(), []));
            return Task.FromResult(ResultadoDaAcao.Feito(venda.Recebimento is null ? "Pacote vendido. A conta a receber já está no financeiro." : $"Pacote vendido e {Formato.Dinheiro(primeira)} recebidos.", id));
        }
    }

    public Task<IReadOnlyList<PacoteDoPacienteNaTela>> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default)
    {
        lock (b.Trava) return Task.FromResult<IReadOnlyList<PacoteDoPacienteNaTela>>(Lista(pacienteId).ToList());
    }

    public Task<ResultadoDaAcao> DevolverSessaoAsync(Guid consumoId, string? motivo, CancellationToken ct = default)
    {
        if ((motivo?.Trim().Length ?? 0) < 3)
        {
            return Task.FromResult(ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { ["motivo"] = "Escreva o motivo (de 3 a 300 letras)." }));
        }

        lock (b.Trava)
        {
            foreach (var lista in b.PorPaciente.Values)
            {
                for (var i = 0; i < lista.Count; i++)
                {
                    var p = lista[i];
                    var h = p.Historico.FirstOrDefault(s => s.ConsumoId == consumoId && !s.Devolvida);
                    if (h is null) continue;
                    var historico = p.Historico.Select(s => s.ConsumoId == consumoId ? s with { Devolvida = true, Motivo = motivo!.Trim() } : s).ToList();
                    lista[i] = p with { Usadas = p.Usadas - 1, Situacao = SituacaoDoPacote.Ativo, Historico = historico };
                    return Task.FromResult(ResultadoDaAcao.Feito("A sessão voltou ao pacote.", consumoId));
                }
            }
        }

        return Task.FromResult(ResultadoDaAcao.Recusado("Sessão não encontrada ou já devolvida."));
    }

    public Task<ResultadoDaAcao> ConverterOrcamentoAsync(Guid orcamentoId, Guid catalogoId, int parcelas, CancellationToken ct = default) =>
        Task.FromResult(ResultadoDaAcao.Recusado("Na prévia, o orçamento não vira pacote: use Particular > Pacotes para vender."));

    private List<PacoteDoPacienteNaTela> Lista(Guid pacienteId)
    {
        if (b.PorPaciente.TryGetValue(pacienteId, out var lista)) return lista;
        var hoje = relogio.Hoje;
        var sessoes = Enumerable.Range(1, 4).Select(i => new SessaoDoPacote(Guid.NewGuid(), hoje.AddDays(-7 * (5 - i)), Guid.NewGuid(), false, null)).ToList();
        lista = [new PacoteDoPacienteNaTela(Guid.NewGuid(), "Fisioterapia · 10 sessões", 4, 10, SituacaoDoPacote.Ativo, hoje.AddDays(150), 900m, 450m, Guid.NewGuid(), sessoes)];
        b.PorPaciente[pacienteId] = lista;
        return lista;
    }
}
