using CDML.Aplicacao.Cadastros.Servicos;

namespace CDML.Aplicacao.Financeiro;

/// <summary>
/// v121 (dono, 17/12/2026): os valores do repasse de um profissional numa tela só, no molde de Serviços e preços. Cada linha é um
/// tipo de atendimento (e a regra geral no topo); cada coluna, o particular ou um convênio. A célula vazia mostra, em cinza, a regra
/// que vale no lugar dela (a mesma escolha do motor do repasse).
/// </summary>
/// <param name="ProfissionalId">O profissional da tabela (nulo: a clínica ainda não tem profissional ativo).</param>
/// <param name="Pode">Quem lê pode mudar? Sem a permissão de configurar repasses, as células ficam só para ler.</param>
/// <param name="ValeDesdeSugerido">v122 (A22): o "Vale desde" que a tela já traz, o 1º dia do mês ainda aberto do repasse.</param>
public sealed record TabelaDoRepasse(IReadOnlyList<OpcaoDeLista> Profissionais, Guid? ProfissionalId, IReadOnlyList<ColunaDoRepasse> Colunas,
    IReadOnlyList<LinhaDoRepasse> Linhas, DateOnly Hoje, bool Pode)
{
    public DateOnly ValeDesdeSugerido => new(Hoje.Year, Hoje.Month, 1);
}

/// <summary>Uma coluna: o Particular (ConvenioId nulo) ou um convênio. PorGuia: operadora ANS, o valor vai pelo código TUSS do atendimento.</summary>
public sealed record ColunaDoRepasse(Guid? ConvenioId, string Nome, bool PorGuia);

/// <param name="Chave">"geral", "tipo:{id}" ou "pacote:{id}": o que o pedido de mudança leva de volta.</param>
public sealed record LinhaDoRepasse(string Chave, string Nome, GrupoDeServicos Grupo, IReadOnlyList<CelulaDoRepasse> Celulas)
{
    public const string Geral = "geral";

    public CelulaDoRepasse? Celula(Guid? convenioId) => Celulas.FirstOrDefault(c => c.ConvenioId == convenioId);
}

/// <summary>
/// O que a célula mostra. Propria: há regra deste profissional só para esta célula (o valor em preto). Sem ela, <see cref="Valor"/> e
/// <see cref="Apoio"/> são os da regra que vale no lugar (em cinza), ou nulos quando nada vale.
/// </summary>
/// <param name="ParaEditar">O valor que o campo abre ("40%", "150,00"); nulo sem regra própria.</param>
/// <param name="PorQueNao">Quando não se edita aqui, a frase do porquê (vai no nome da célula para o leitor de tela).</param>
public sealed record CelulaDoRepasse(Guid? ConvenioId, string? Valor, string? Apoio, bool Propria, string? ParaEditar, bool Editavel, string? PorQueNao = null)
{
    /// <summary>
    /// O que a célula diz ao leitor de tela. v122 (A11): sem valor nenhum não "vem de outra regra": fica fora do repasse.
    /// </summary>
    public string EmFrase() => Valor is null ? "sem regra: fica fora do repasse"
        : $"{Valor} {Apoio}".Trim() + (Propria ? string.Empty : " (vem de outra regra)");
}

/// <summary>
/// Mudar uma célula. Texto: "150" (R$) ou "40%"; vazio tira o valor próprio e a célula volta à regra de cima. ValeDesde (v122, A22):
/// o primeiro dia do valor novo, até hoje (nulo: hoje); a regra de antes fecha na véspera. Dia já fechado não muda.
/// </summary>
public sealed record PedidoDeValorDoRepasse(Guid ProfissionalId, string Linha, Guid? ConvenioId, string? Texto, DateOnly? ValeDesde = null);
