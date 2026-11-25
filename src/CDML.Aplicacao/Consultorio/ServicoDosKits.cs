using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Consultorio;

/// <summary>Um kit por diagnóstico na tela: as partes, se é do médico logado ("Meu") e de quem é.</summary>
public sealed record KitNaTela(Guid Id, string Nome, IReadOnlyList<string> Cids, string? TextoDaEvolucao, IReadOnlyList<string> ItensDaReceita, string? Orientacoes,
    IReadOnlyList<string> Exames, int? RetornoEmDias, bool Compartilhado, bool Meu, string Autor);

/// <summary>As partes de um kit que o médico marcou para aplicar.</summary>
[Flags]
public enum PartesDoKit
{
    Nenhuma = 0,
    Evolucao = 1,
    Receita = 2,
    Exames = 4,
    Retorno = 8,
}

/// <summary>
/// Os kits por diagnóstico (dono, 22/11/2026): o médico salva, edita, compartilha e arquiva os dele; no atendimento, a busca acha
/// pelo nome ou pelo CID e aplicar só preenche rascunhos (a tela). O motor registra na trilha o que foi aplicado; nada é emitido
/// nem assinado aqui (a receita e o pedido de exame saem pelos caminhos de sempre, com o aviso de alergia).
/// </summary>
public interface IServicoDosKits
{
    /// <summary>Os do médico e os compartilhados com a clínica (os dele primeiro), filtrados pela busca (nome ou CID).</summary>
    Task<IReadOnlyList<KitNaTela>> KitsAsync(string? busca = null, CancellationToken ct = default);

    Task<Resultado<Guid>> SalvarAsync(Guid? kitId, DadosDoKit dados, CancellationToken ct = default);

    Task<Resultado> ArquivarAsync(Guid kitId, CancellationToken ct = default);

    /// <summary>A trilha da aplicação no atendimento de hoje (o que foi marcado). Não grava nada clínico: os rascunhos são da tela.</summary>
    Task<Resultado> RegistrarAplicacaoAsync(Guid atendimentoId, Guid kitId, PartesDoKit partes, CancellationToken ct = default);
}

public sealed class ServicoDosKits(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : BaseDoConsultorio(dados, usuario, relogio), IServicoDosKits
{
    public async Task<IReadOnlyList<KitNaTela>> KitsAsync(string? busca = null, CancellationToken ct = default)
    {
        // Quem não atende não tem kit: lista vazia, sem erro.
        if (!Usuario.Pode(PermissoesDoConsultorio.Atender) || await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false) is not { } eu) return [];
        var linhas = await Dados.ListarAsync(
            from k in Dados.Ler<KitDeDiagnostico>().Where(k => k.Ativo && (k.ProfissionalId == eu.Id || k.Compartilhado))
            join p in Dados.Ler<ProfissionalDaClinica>() on k.ProfissionalId equals p.Id
            select new { K = k, Autor = p.Nome }, ct).ConfigureAwait(false);
        return linhas.Where(l => l.K.Atende(busca))
            .Select(l => Na(l.K, l.K.ProfissionalId == eu.Id, l.Autor))
            .OrderByDescending(k => k.Meu).ThenBy(k => k.Nome, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), true)).ToList();
    }

    public static KitNaTela Na(KitDeDiagnostico k, bool meu, string autor)
    {
        ArgumentNullException.ThrowIfNull(k);
        return new KitNaTela(k.Id, k.Nome, k.Cids, k.TextoDaEvolucao, k.ItensDaReceita, k.Orientacoes, k.Exames, k.RetornoEmDias, k.Compartilhado, meu, autor);
    }

    public Task<Resultado<Guid>> SalvarAsync(Guid? kitId, DadosDoKit dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
            KitDeDiagnostico k;
            if (kitId is { } id)
            {
                k = await ObterAsync(Dados.Consultar<KitDeDiagnostico>().Where(x => x.Id == id), "Kit não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
                if (k.ProfissionalId != eu.Id) throw new SemPermissaoException("Este kit é de outro profissional: só quem criou edita.");
                k.Alterar(dados, Agora);
                Auditar("consultorio.kit", nameof(KitDeDiagnostico), k.Id, $"Kit \"{k.Nome}\" alterado{(k.Compartilhado ? "; compartilhado com a clínica" : string.Empty)}");
            }
            else
            {
                k = KitDeDiagnostico.Criar(eu.Id, dados, Agora);
                Dados.Adicionar(k);
                Auditar("consultorio.kit", nameof(KitDeDiagnostico), k.Id, $"Kit \"{k.Nome}\" criado{(k.Compartilhado ? "; compartilhado com a clínica" : string.Empty)}");
            }

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return k.Id;
        }, ct);

    public Task<Resultado> ArquivarAsync(Guid kitId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
            var k = await ObterAsync(Dados.Consultar<KitDeDiagnostico>().Where(x => x.Id == kitId), "Kit não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
            if (k.ProfissionalId != eu.Id) throw new SemPermissaoException("Este kit é de outro profissional: só quem criou arquiva.");
            k.Arquivar(Agora);
            Auditar("consultorio.kit-arquivado", nameof(KitDeDiagnostico), k.Id, $"Kit \"{k.Nome}\" arquivado");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> RegistrarAplicacaoAsync(Guid atendimentoId, Guid kitId, PartesDoKit partes, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            var at = await MeuAtendimentoAsync(atendimentoId, ct).ConfigureAwait(false);
            if (at.Finalizado) throw new RegraVioladaException("Este atendimento já foi finalizado: o kit não se aplica mais.", "kit");
            if (partes == PartesDoKit.Nenhuma) throw new RegraVioladaException("Marque ao menos uma parte do kit para aplicar.", "kit");
            var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
            var k = await ObterAsync(Dados.Ler<KitDeDiagnostico>().Where(x => x.Id == kitId && x.Ativo && (x.ProfissionalId == eu.Id || x.Compartilhado)),
                "Kit não encontrado: recarregue a tela.", "kit", ct).ConfigureAwait(false);
            // Sem o nome do kit na trilha: ele é o do diagnóstico (a auditoria da gestão não mostra conteúdo clínico).
            Auditar("consultorio.kit-aplicado", nameof(AtendimentoClinico), at.Id, $"Kit aplicado como rascunho ({Descrever(partes)}); nada emitido");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public static string Descrever(PartesDoKit partes)
    {
        var lista = new List<string>();
        if (partes.HasFlag(PartesDoKit.Evolucao)) lista.Add("evolução");
        if (partes.HasFlag(PartesDoKit.Receita)) lista.Add("receita");
        if (partes.HasFlag(PartesDoKit.Exames)) lista.Add("exames");
        if (partes.HasFlag(PartesDoKit.Retorno)) lista.Add("retorno");
        return string.Join(", ", lista);
    }
}
