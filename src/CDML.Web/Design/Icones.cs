namespace CDML.Web.Design;

/// <summary>
/// Os ícones do design system: linha de 16 px, traço do token --icone-traco. Ícone só com função
/// (menu, botão, estado); nunca enfeite em cada item de lista. Desenhos vindos do design v2 aprovado.
/// </summary>
public static class Icones
{
    public static readonly IReadOnlyDictionary<string, string> Desenhos = new Dictionary<string, string>
    {
        ["inicio"] = "<path d=\"M2.5 7.5 8 3l5.5 4.5V13a1 1 0 0 1-1 1h-2.5v-4h-4v4H3.5a1 1 0 0 1-1-1z\"/>",
        ["carteira"] = "<path d=\"M2.5 5h9.5a1.5 1.5 0 0 1 1.5 1.5v6A1.5 1.5 0 0 1 12 14H4a1.5 1.5 0 0 1-1.5-1.5z\"/><path d=\"M2.5 5V4A1.5 1.5 0 0 1 4 2.5h7\"/><path d=\"M10.5 9.5h.5\"/>",
        ["ajustes"] = "<path d=\"M2.5 5h6M11.5 5h2M10 3.5v3M2.5 11h2M7.5 11h6M6 9.5v3\"/>",
        ["painel"] = "<rect x=\"2\" y=\"2\" width=\"5\" height=\"6\" rx=\"1.5\"/><rect x=\"9\" y=\"2\" width=\"5\" height=\"3.5\" rx=\"1.5\"/><rect x=\"2\" y=\"10\" width=\"5\" height=\"4\" rx=\"1.5\"/><rect x=\"9\" y=\"7.5\" width=\"5\" height=\"6.5\" rx=\"1.5\"/>",
        ["receber"] = "<path d=\"M12 4 4 12M4 6v6h6\"/>",
        ["pagar"] = "<path d=\"m4 12 8-8M6 4h6v6\"/>",
        ["conciliar"] = "<path d=\"M3 5h9l-2.5-2.5M13 11H4l2.5 2.5\"/>",
        ["fluxo"] = "<path d=\"M2 13h12\"/><path d=\"m3 10 3-3 2.5 2L13 4.5\"/>",
        ["repasse"] = "<circle cx=\"6\" cy=\"5.5\" r=\"2.5\"/><path d=\"M2 13.5c.5-2.5 2-3.5 4-3.5s3.5 1 4 3.5\"/><path d=\"M11 4.5a2 2 0 0 1 0 4M12.5 10.5c.8.6 1.3 1.6 1.5 3\"/>",
        ["guia"] = "<path d=\"M4 1.5h5.5L13 5v9.5H4z\"/><path d=\"M9.5 1.5V5H13M6.5 8.5h4M6.5 11h3\"/>",
        ["lote"] = "<path d=\"m8 2 6 3-6 3-6-3z\"/><path d=\"m2 8 6 3 6-3M2 11l6 3 6-3\"/>",
        ["convenio"] = "<path d=\"M8 1.8 13.5 4v4c0 3.2-2.3 5.4-5.5 6.2C4.8 13.4 2.5 11.2 2.5 8V4z\"/><path d=\"M8 5.5v5M5.5 8h5\"/>",
        ["roteiro"] = "<path d=\"M3 14V2.5M3 3h8l-1.5 2.5L11 8H3\"/>",
        ["usuarios"] = "<circle cx=\"8\" cy=\"5.5\" r=\"3\"/><path d=\"M2.5 14c.7-3 2.8-4.5 5.5-4.5s4.8 1.5 5.5 4.5\"/>",
        ["cadeado"] = "<rect x=\"3\" y=\"7\" width=\"10\" height=\"7\" rx=\"2\"/><path d=\"M5.5 7V5a2.5 2.5 0 0 1 5 0v2\"/>",
        ["busca"] = "<circle cx=\"7\" cy=\"7\" r=\"4.5\"/><path d=\"m10.5 10.5 3.5 3.5\"/>",
        ["fechar"] = "<path d=\"m4 4 8 8m0-8-8 8\"/>",
        ["seta"] = "<path d=\"m4 6 4 4 4-4\"/>",
        ["direita"] = "<path d=\"m6 4 4 4-4 4\"/>",
        ["esquerda"] = "<path d=\"m10 4-4 4 4 4\"/>",
        ["abre"] = "<path d=\"m4 6 4 4 4-4\"/>",
        ["check"] = "<path d=\"m3.5 8.5 3 3 6-7\"/>",
        ["info"] = "<circle cx=\"8\" cy=\"8\" r=\"6.5\"/><path d=\"M8 7.5v3.5M8 5v.5\"/>",
        ["atencao"] = "<path d=\"M8 2 14.5 13.5h-13z\"/><path d=\"M8 6.5v3M8 11.5v.5\"/>",
        ["erro"] = "<circle cx=\"8\" cy=\"8\" r=\"6.5\"/><path d=\"m5.5 5.5 5 5m0-5-5 5\"/>",
        ["relogio"] = "<circle cx=\"8\" cy=\"8\" r=\"6.5\"/><path d=\"M8 4.5V8l2.5 1.5\"/>",
        ["sol"] = "<circle cx=\"8\" cy=\"8\" r=\"3\"/><path d=\"M8 1v1.5M8 13.5V15M1 8h1.5M13.5 8H15M3 3l1 1M12 12l1 1M3 13l1-1M12 4l1-1\"/>",
        ["lua"] = "<path d=\"M13.5 9.5A6 6 0 0 1 6.5 2.5a6 6 0 1 0 7 7z\"/>",
        ["calendario"] = "<rect x=\"2\" y=\"3\" width=\"12\" height=\"11\" rx=\"2\"/><path d=\"M2 6.5h12M5 1.5v3M11 1.5v3\"/>",
        ["arquivo"] = "<path d=\"M4 1.5h5.5L13 5v9.5H4z\"/><path d=\"M9.5 1.5V5H13\"/>",
        ["enviar"] = "<path d=\"M8 11V2.5M4.5 6 8 2.5 11.5 6M2.5 11v2.5h11V11\"/>",
        ["baixar"] = "<path d=\"M8 2.5V11M4.5 7.5 8 11l3.5-3.5M2.5 11v2.5h11V11\"/>",
        ["banco"] = "<path d=\"M2 6 8 2.5 14 6M3 6.5v6M6.3 6.5v6M9.7 6.5v6M13 6.5v6M2 13.5h12\"/>",
        ["cartao"] = "<rect x=\"1.5\" y=\"3.5\" width=\"13\" height=\"9\" rx=\"2\"/><path d=\"M1.5 6.5h13M4 10h3\"/>",
        ["dinheiro"] = "<rect x=\"1.5\" y=\"4\" width=\"13\" height=\"8\" rx=\"2\"/><circle cx=\"8\" cy=\"8\" r=\"1.8\"/>",
        ["pix"] = "<path d=\"m8 1.8 6.2 6.2L8 14.2 1.8 8z\"/><path d=\"M5.5 8h5\"/>",
        ["estetoscopio"] = "<path d=\"M4 2v4a3 3 0 0 0 6 0V2\"/><path d=\"M7 9v1.5a3 3 0 0 0 6 0V9\"/><circle cx=\"13\" cy=\"7.5\" r=\"1.5\"/>",
        ["predio"] = "<rect x=\"3\" y=\"2\" width=\"10\" height=\"12\" rx=\"1\"/><path d=\"M6 5h1M9 5h1M6 8h1M9 8h1M7 14v-3h2v3\"/>",
        ["casa"] = "<path d=\"m2 7.5 6-5 6 5\"/><path d=\"M3.5 6.5V14h9V6.5\"/>",
        ["material"] = "<path d=\"M5 2h6v3l2 3v6H3V8l2-3z\"/><path d=\"M3 8h10\"/>",
        ["imposto"] = "<path d=\"M4 1.5h8v13l-2-1.3-2 1.3-2-1.3-2 1.3z\"/><path d=\"m6 10 4-4M6.2 6.2h.1M9.8 9.8h.1\"/>",
        ["pessoa"] = "<circle cx=\"8\" cy=\"5.5\" r=\"3\"/><path d=\"M2.5 14c.7-3 2.8-4.5 5.5-4.5s4.8 1.5 5.5 4.5\"/>",
        ["salvar"] = "<path d=\"M4 2h8v12l-4-3-4 3z\"/>",
        ["mais"] = "<path d=\"M8 3v10M3 8h10\"/>",
        ["sino"] = "<path d=\"M4 11V7a4 4 0 0 1 8 0v4l1 1.5H3z\"/><path d=\"M6.5 14a1.6 1.6 0 0 0 3 0\"/>",
        ["mais-acoes"] = "<circle cx=\"3.5\" cy=\"8\" r=\".6\"/><circle cx=\"8\" cy=\"8\" r=\".6\"/><circle cx=\"12.5\" cy=\"8\" r=\".6\"/>",
        ["sobe"] = "<path d=\"m3 11 4-4 2.5 2.5L13 6\"/><path d=\"M10 6h3v3\"/>",
        ["desce"] = "<path d=\"m3 5 4 4 2.5-2.5L13 10\"/><path d=\"M10 10h3V7\"/>",
        ["escudo"] = "<path d=\"M8 1.8 13.5 4v4c0 3.2-2.3 5.4-5.5 6.2C4.8 13.4 2.5 11.2 2.5 8V4z\"/><path d=\"m5.5 8 1.8 1.8L10.8 6.3\"/>",
        ["telefone"] = "<path d=\"M5.6 2.5H3.4c-.5 0-.9.4-.9.9 0 5.6 4.5 10.1 10.1 10.1.5 0 .9-.4.9-.9v-2.2L10.9 9.4 9.6 10.7A7.6 7.6 0 0 1 5.3 6.4L6.6 5.1z\"/>",
        ["celular"] = "<rect x=\"4\" y=\"1.5\" width=\"8\" height=\"13\" rx=\"2\"/><path d=\"M7 12h2\"/>",
        ["pausa"] = "<circle cx=\"8\" cy=\"8\" r=\"6.5\"/><path d=\"M6.5 5.5v5M9.5 5.5v5\"/>",
        ["encerrado"] = "<circle cx=\"8\" cy=\"8\" r=\"6.5\"/><path d=\"M4 12 12 4\"/>",
        // A moldura: recolher e abrir o menu do módulo (o painel ao lado do trilho); a seta diz para onde ele vai.
        ["menu-recolher"] = "<rect x=\"1.5\" y=\"2.5\" width=\"13\" height=\"11\" rx=\"2\"/><path d=\"M6 2.5v11M11 6 9 8l2 2\"/>",
        ["menu-abrir"] = "<rect x=\"1.5\" y=\"2.5\" width=\"13\" height=\"11\" rx=\"2\"/><path d=\"M6 2.5v11M9.5 6l2 2-2 2\"/>",
        ["teclado"] ="<rect x=\"1.5\" y=\"4\" width=\"13\" height=\"8\" rx=\"2\"/><path d=\"M4 7h.1M6.5 7h.1M9 7h.1M11.5 7h.1M5 9.5h6\"/>",
        ["lampada"] = "<path d=\"M5.5 10.5a4.5 4.5 0 1 1 5 0V12h-5z\"/><path d=\"M6 14h4\"/>",
        ["lixeira"] = "<path d=\"M2.5 4.5h11M6 4.5V2.5h4v2M4 4.5l.8 9.5h6.4l.8-9.5\"/>",
        ["barras"] = "<path d=\"M2 14h12\"/><path d=\"M4 14V9M8 14V3M12 14V6.5\"/>",
        ["recepcao"] = "<path d=\"M3 11.5a5 5 0 0 1 10 0\"/><path d=\"M1.5 11.5h13M2.5 14h11M8 4.5v2M6.5 4.5h3\"/>",
        ["recurso"] = "<path d=\"M3 8a5 5 0 1 0 1.5-3.5\"/><path d=\"M3 2.5v3h3\"/>",
    };

    /// <summary>O desenho do ícone; nome desconhecido é defeito de quem escreveu a tela, e falha alto.</summary>
    public static string Desenho(string nome) => Desenhos.TryGetValue(nome, out var d)
        ? d
        : throw new ArgumentException($"Ícone desconhecido: {nome}.", nameof(nome));
}
