using CDML.Aplicacao.Cobranca.Portas;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using Regua = CDML.Dominio.Cobranca;

namespace CDML.Aplicacao.Financeiro.Cobranca;

/// <summary>
/// As parcelas a receber como a régua de cobrança as enxerga. Lê pelo núcleo financeiro (a régua
/// nunca lê as tabelas do financeiro). Só contas a receber; título cancelado não entra na lista de
/// abertas. Paciente e demais devedores → particular; convênio → convênio (vira aviso interno na régua).
/// É porta de sistema (a régua roda em segundo plano): não confere permissão de usuário.
/// </summary>
public sealed class LeituraDeTitulosParaCobranca(IDadosDoFinanceiro dados) : ILeituraDeTitulosParaCobranca
{
    public async Task<IReadOnlyList<Regua.ParcelaParaCobranca>> ParcelasEmAbertoAsync(DateOnly vencendoAte, CancellationToken ct = default)
    {
        var lista = await dados.ListarAsync(
            from p in dados.Ler<Parcela>()
            join t in dados.Ler<Titulo>() on p.TituloId equals t.Id
            join c in dados.Ler<Contraparte>() on t.ContraparteId equals c.Id
            where t.Natureza == NaturezaDoTitulo.Receber && t.CanceladoEm == null && p.ValorBaixado < p.Valor && p.Vencimento <= vencendoAte
            orderby p.Vencimento, c.Nome
            select new
            {
                p.Id,
                TituloId = t.Id,
                c.Tipo,
                DevedorId = c.Id,
                c.Nome,
                c.Email,
                c.Telefone,
                ConsenteEmail = c.Consentimento.Email,
                ConsenteWhatsApp = c.Consentimento.WhatsApp,
                Saldo = p.Valor - p.ValorBaixado,
                p.Vencimento,
                t.Descricao,
                p.Numero,
                Total = dados.Ler<Parcela>().Count(o => o.TituloId == t.Id),
            },
            ct).ConfigureAwait(false);

        return lista.Select(x => new Regua.ParcelaParaCobranca(
            x.Id,
            x.TituloId,
            x.Tipo == TipoDeContraparte.Convenio ? Regua.OrigemDoTitulo.Convenio : Regua.OrigemDoTitulo.Particular,
            x.DevedorId,
            x.Nome,
            x.Email,
            x.Telefone,
            x.ConsenteEmail,
            x.ConsenteWhatsApp,
            PediuParaNaoReceber: false,
            x.Saldo,
            x.Vencimento,
            Regua.SituacaoDaParcela.EmAberto,
            x.Total > 1 ? $"{x.Descricao} · parcela {x.Numero} de {x.Total}" : x.Descricao)).ToList();
    }

    public async Task<IReadOnlyList<Regua.SituacaoAtualDaParcela>> SituacaoDasParcelasAsync(IReadOnlyCollection<Guid> parcelas, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(parcelas);
        if (parcelas.Count == 0)
        {
            return [];
        }

        var ids = parcelas.Distinct().ToList();
        var lista = await dados.ListarAsync(
            from p in dados.Ler<Parcela>()
            join t in dados.Ler<Titulo>() on p.TituloId equals t.Id
            where ids.Contains(p.Id) && t.Natureza == NaturezaDoTitulo.Receber
            select new { p.Id, p.Valor, p.ValorBaixado, p.UltimaBaixaEm, Cancelado = t.CanceladoEm != null },
            ct).ConfigureAwait(false);

        return lista.Select(x =>
        {
            // Mesma regra do núcleo: Aberta, Vencida e EmParte são "em aberto" para a régua.
            var situacao = Parcela.CalcularSituacao(x.Valor, x.ValorBaixado, DateOnly.MaxValue, x.Cancelado, DateOnly.MinValue);
            return situacao switch
            {
                SituacaoDaParcela.Cancelada => new Regua.SituacaoAtualDaParcela(x.Id, Regua.SituacaoDaParcela.Cancelada, 0m, null, x.ValorBaixado),
                SituacaoDaParcela.Quitada => new Regua.SituacaoAtualDaParcela(x.Id, Regua.SituacaoDaParcela.Paga, 0m, x.UltimaBaixaEm, x.ValorBaixado),
                _ => new Regua.SituacaoAtualDaParcela(x.Id, Regua.SituacaoDaParcela.EmAberto, x.Valor - x.ValorBaixado, null, x.ValorBaixado),
            };
        }).ToList();
    }
}

/// <summary>
/// Identificação da clínica para a régua, da configuração do financeiro: nome, razão social e
/// telefone da clínica; CNPJ e endereço do recibo; chave, nome e cidade do PIX. O que não foi
/// configurado volta nulo e a régua recusa o envio sem razão social, CNPJ e endereço (CDC 42-A).
/// </summary>
public sealed class DadosDaClinicaParaCobrancaDoFinanceiro(IDadosDoFinanceiro dados) : IDadosDaClinicaParaCobranca
{
    public async Task<DadosDaClinicaParaCobranca> ObterAsync(CancellationToken ct = default)
    {
        var c = await dados.PrimeiroAsync(dados.Ler<ConfiguracaoDoFinanceiro>().Where(x => x.Id == ConfiguracaoDoFinanceiro.IdUnico), ct).ConfigureAwait(false)
            ?? ConfiguracaoDoFinanceiro.Padrao();
        var cnpj = c.DocumentoDoRecebedor is { } doc && DocumentoFiscal.TentarLer(doc, out var lido, out _) ? lido!.Formatado : c.DocumentoDoRecebedor;
        return new DadosDaClinicaParaCobranca(
            c.NomeDaClinica ?? c.RazaoSocial ?? c.NomeDoRecebedor ?? "a clínica",
            c.TelefoneDaClinica ?? string.Empty,
            c.RazaoSocial,
            cnpj,
            c.EnderecoNoRecibo,
            c.ChavePix,
            c.NomeDoRecebedor is null ? null : SemAcento(c.NomeDoRecebedor, 25),
            c.CidadeDoRecebedor is null ? null : SemAcento(c.CidadeDoRecebedor, 15));
    }

    private static string SemAcento(string texto, int maximo)
    {
        var limpo = TextoDeExtrato.Normalizar(texto);
        return limpo.Length > maximo ? limpo[..maximo] : limpo;
    }
}

/// <summary>As faixas de atraso que o gestor configurou no financeiro; sem configuração, o padrão.</summary>
public sealed class FaixasDeAtrasoDaClinicaDoFinanceiro(IDadosDoFinanceiro dados) : IFaixasDeAtrasoDaClinica
{
    public async Task<Regua.FaixasDeAtraso> ObterAsync(CancellationToken ct = default)
    {
        var limites = await dados.PrimeiroAsync(
            dados.Ler<ConfiguracaoDoFinanceiro>().Where(x => x.Id == ConfiguracaoDoFinanceiro.IdUnico).Select(x => x.LimitesDasFaixasDeAtraso), ct).ConfigureAwait(false);
        return limites is { Length: > 0 } ? new Regua.FaixasDeAtraso(limites) : Regua.FaixasDeAtraso.Padrao;
    }
}

/// <summary>
/// Usuário das tarefas automáticas (geração diária das recorrências). Sem Id: a trilha mostra o
/// nome e fica claro que ninguém fez login. Tem só as permissões que a tarefa precisa.
/// </summary>
public sealed class UsuarioDoSistema(string nome, IEnumerable<string> permissoes) : IUsuarioAtual
{
    private readonly HashSet<string> _permissoes = [.. permissoes];

    public Guid? Id => null;

    public string Nome { get; } = nome;

    public bool Pode(string permissao) => _permissoes.Contains(permissao);
}
