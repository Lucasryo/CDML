using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Cadastros.Profissionais;

/// <summary>
/// O passo "Valores e repasse" do cadastro do profissional (rodada v88): o preço da consulta e do retorno da especialidade (Tabela
/// do particular) e o repasse padrão do profissional. Nulo = não mexe.
/// </summary>
public sealed record ValoresDoProfissional(decimal? PrecoDaConsulta, decimal? PrecoDoRetorno, TipoDeRepasse? TipoDoRepasse, decimal? ValorDoRepasse);

/// <summary>
/// A porta do Financeiro para o passo "Valores e repasse" (contrato em Shared/CDML/guias-v88/CONTRATOS.md). A Clínica chama
/// <see cref="GravarAsync"/> dentro da transação do "Cadastrar": se o Financeiro recusar, nada do profissional fica gravado.
/// </summary>
public interface IGravacaoDosValoresDoProfissional
{
    /// <summary>O que já vale hoje (preço da especialidade e repasse padrão do profissional), para o passo mostrar "usar este".</summary>
    Task<ValoresDoProfissional> LerAsync(Guid? profissionalId, string? especialidade, CancellationToken ct = default);

    /// <summary>
    /// Grava com um Dados.SalvarAsync só, sem transação própria. Preço mudou = vigência nova; repasse mudou = encerra a regra padrão e
    /// cria a nova. Recusa = Resultado com o Campo (precoDaConsulta, precoDoRetorno, tipoDoRepasse, valorDoRepasse).
    /// </summary>
    Task<Resultado> GravarAsync(Guid profissionalId, string? especialidade, ValoresDoProfissional valores, CancellationToken ct = default);
}
