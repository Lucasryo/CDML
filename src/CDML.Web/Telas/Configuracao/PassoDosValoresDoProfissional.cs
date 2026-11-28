namespace CDML.Web.Telas.Configuracao;

/// <summary>
/// O componente do passo "Valores e repasse" (do Financeiro), achado sem referência direta: o guia do profissional o desenha com
/// DynamicComponent. Sem registro, o passo diz que valores e repasse ficam em Repasses. Parâmetros do componente: Guid? ProfissionalId,
/// string? Especialidade, ValoresDoProfissional? Valores, EventCallback&lt;ValoresDoProfissional&gt; ValoresChanged,
/// IReadOnlyDictionary&lt;string, string&gt;? Erros.
/// </summary>
public sealed record PassoDosValoresDoProfissional(Type Componente);
