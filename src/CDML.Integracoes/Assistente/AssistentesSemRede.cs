using CDML.Aplicacao.Portas;

namespace CDML.Integracoes.Assistente;

/// <summary>O padrão: nada configurado, nada sai. A tela nem mostra as ações (<see cref="Configurado"/> é falso).</summary>
public sealed class AssistenteDesligado : IAssistenteClinico
{
    public bool Configurado => false;

    public string Fornecedor => "Desligado";

    public Task<RespostaDoAssistente> PedirAsync(PedidoAoAssistente pedido, CancellationToken ct = default) =>
        Task.FromResult(RespostaDoAssistente.Falha(DesfechoExterno.NaoConfigurado, "O assistente não está configurado nesta instalação."));
}

/// <summary>
/// Para os testes e a prévia: uma proposta fictícia e DETERMINÍSTICA, sem rede e sem modelo. Separa as frases do rascunho por palavras
/// simples (sinais e exame em "O", conduta em "P"); nos pontos, cruza as alergias com os medicamentos pela palavra. Guarda o último
/// pedido recebido para o teste provar o que teria saído do servidor.
/// </summary>
public sealed class AssistenteFalso : IAssistenteClinico
{
    private static readonly string[] DoObjetivo = ["pa ", "pa:", "fc", "fr ", "temp", "sat", "peso", "ausculta", "exame", "orofaringe", "abdome", "mmhg", "bpm", "°c"];
    private static readonly string[] DoPlano = ["conduta", "prescrev", "oriento", "orientad", "retorno", "solicito", "pedido", "encaminh", "mantenho", "inicio"];

    public bool Configurado => true;

    public string Fornecedor => "Assistente de demonstração";

    public PedidoAoAssistente? UltimoPedido { get; private set; }

    public int Pedidos { get; private set; }

    public Task<RespostaDoAssistente> PedirAsync(PedidoAoAssistente pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        UltimoPedido = pedido;
        Pedidos++;
        var frases = pedido.Rascunho.Split(['.', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(f => f.Length > 0).ToList();
        if (pedido.Caso == CasoDoAssistente.OrganizarEmSoap)
        {
            var objetivo = frases.Where(f => Tem(f, DoObjetivo)).ToList();
            var plano = frases.Where(f => !objetivo.Contains(f) && Tem(f, DoPlano)).ToList();
            var subjetivo = frases.Except(objetivo).Except(plano).ToList();
            return Task.FromResult(new RespostaDoAssistente(DesfechoExterno.Sucesso,
                new SoapProposto(Juntar(subjetivo), Juntar(objetivo), "Não informado.", Juntar(plano)), [], null));
        }

        var pontos = new List<PontoProposto>();
        foreach (var alergia in pedido.Alergias)
        {
            var palavra = alergia.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? alergia;
            if (pedido.Medicamentos.Concat([pedido.Rascunho]).Any(m => m.Contains(palavra, StringComparison.OrdinalIgnoreCase)))
            {
                pontos.Add(new PontoProposto("alergia", $"Alergia registrada a {alergia}: confira se algum item da receita contém a mesma substância."));
            }
        }

        if (pedido.Medicamentos.Count > 0) pontos.Add(new PontoProposto("omissao", "Confira se dose, via e duração estão escritas em cada item da receita."));
        return Task.FromResult(new RespostaDoAssistente(DesfechoExterno.Sucesso, null, pontos, null));
    }

    private static bool Tem(string frase, string[] termos) => termos.Any(t => (frase.ToLowerInvariant() + " ").Contains(t, StringComparison.Ordinal));

    private static string Juntar(List<string> frases) => frases.Count == 0 ? "Não informado." : string.Join(". ", frases) + ".";
}
