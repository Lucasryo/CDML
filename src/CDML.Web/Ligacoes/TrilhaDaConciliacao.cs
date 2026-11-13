using CDML.Web.Contratos;
using CDML.Web.Design;

namespace CDML.Web.Ligacoes;

/// <summary>
/// O que a tela de Conciliação já sabe, num momento: o arquivo escolhido, se está lendo, a prévia, o painel da conta (depois
/// de importar), se está confirmando e a falha da última confirmação. Nada aqui é calculado: vem do serviço ou do clique.
/// </summary>
public sealed record SituacaoDaConciliacao(
    string? NomeDaConta,
    string? Arquivo,
    bool LendoArquivo,
    PreviaDaImportacao? Previa,
    PainelDaConciliacao? Painel,
    bool Confirmando = false,
    string? FalhaAoConfirmar = null,
    string? Aberta = null,
    string? Anuncio = null);

/// <summary>
/// "Importar extrato" como Trilha viva: arquivo escolhido → linhas lidas → pares sugeridos → confirmar → explicar a diferença.
/// Só traduz a <see cref="SituacaoDaConciliacao"/> em estados (nenhuma regra nova): "atual" só enquanto lê ou confirma de
/// verdade; "precisa de você" onde a próxima ação é da pessoa; falha na etapa, com "Tentar de novo".
/// </summary>
public static class TrilhaDaConciliacao
{
    public const string ConfirmarSugeridas = "confirmar-sugeridas";
    public const string TentarDeNovo = "tentar-de-novo";
    public const string VerSemPar = "ver-sem-par";
    private const string PrecisaDeVoce = "Precisa de você";

    public static EstadoTrilha Montar(SituacaoDaConciliacao s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var importado = s.Painel is { Linhas: > 0 };
        var etapas = new List<EtapaDaTrilha>
        {
            Arquivo(s, importado),
            Linhas(s, importado),
            Pares(s, importado),
        };
        var confirmar = Confirmar(s, importado);
        etapas.Add(confirmar);
        etapas.Add(Diferenca(s, confirmar.Estado == EstadoDaEtapa.Feita));
        return new EstadoTrilha("Importar extrato", etapas, s.NomeDaConta, Aberta: s.Aberta, Anuncio: s.Anuncio);
    }

    private static EtapaDaTrilha Arquivo(SituacaoDaConciliacao s, bool importado) =>
        s.Arquivo is { } nome ? new("arquivo", "Arquivo escolhido", EstadoDaEtapa.Feita, nome)
        : importado ? new("arquivo", "Arquivo escolhido", EstadoDaEtapa.Feita, "extrato já importado")
        : new("arquivo", "Arquivo escolhido", EstadoDaEtapa.Espera, "OFX ou planilha do banco", PrecisaDeVoce);

    private static EtapaDaTrilha Linhas(SituacaoDaConciliacao s, bool importado)
    {
        if (s.LendoArquivo) return new("linhas", "Linhas lidas", EstadoDaEtapa.Atual, Selo: "Lendo");
        if (s.Previa is { } p)
        {
            return new("linhas", "Linhas lidas", EstadoDaEtapa.Feita, Formato.Quantos(p.Linhas.Count, "linha", "linhas"),
                Subs: [new("Entram", p.Novas.ToString(Formato.PtBr)), new("Já importadas", p.JaImportadas.ToString(Formato.PtBr)), new("Recusadas, com o motivo", p.Recusadas.ToString(Formato.PtBr))]);
        }

        return importado
            ? new("linhas", "Linhas lidas", EstadoDaEtapa.Feita, Formato.Quantos(s.Painel!.Linhas, "linha", "linhas"))
            : new("linhas", "Linhas lidas", EstadoDaEtapa.Pendente);
    }

    private static EtapaDaTrilha Pares(SituacaoDaConciliacao s, bool importado)
    {
        if (!importado) return new("pares", "Pares sugeridos", EstadoDaEtapa.Pendente, s.Previa is null ? null : "depois de importar");
        var p = s.Painel!;
        var detalhe = p.Sugeridas > 0 ? Formato.Quantos(p.Sugeridas, "sugerido", "sugeridos")
            : p.Conciliadas > 0 ? Formato.Quantos(p.Conciliadas, "conciliado", "conciliados")
            : "nenhum par sugerido";
        return new("pares", "Pares sugeridos", EstadoDaEtapa.Feita, detalhe,
            Subs: [new("Sugeridos", p.Sugeridas.ToString(Formato.PtBr)), new("Conciliados", p.Conciliadas.ToString(Formato.PtBr)), new("Sem par", p.SemPar.ToString(Formato.PtBr))]);
    }

    private static EtapaDaTrilha Confirmar(SituacaoDaConciliacao s, bool importado)
    {
        if (!importado) return new("confirmar", "Confirmar", EstadoDaEtapa.Pendente);
        if (s.Confirmando) return new("confirmar", "Confirmar", EstadoDaEtapa.Atual, Selo: "Confirmando");
        if (s.FalhaAoConfirmar is not null)
        {
            return new("confirmar", "Confirmar", EstadoDaEtapa.Falha, "Nada foi confirmado", "Falhou", new AcaoDaEtapa(TentarDeNovo, "Tentar de novo"));
        }

        var p = s.Painel!;
        return p.Sugeridas > 0
            ? new("confirmar", "Confirmar", EstadoDaEtapa.Espera, Formato.Quantos(p.Sugeridas, "par para conferir", "pares para conferir"), PrecisaDeVoce,
                new AcaoDaEtapa(ConfirmarSugeridas, p.Sugeridas == 1 ? "Confirmar a sugerida" : $"Confirmar as {p.Sugeridas}"))
            : new("confirmar", "Confirmar", EstadoDaEtapa.Feita, Formato.Quantos(p.Conciliadas, "conciliada", "conciliadas"));
    }

    private static EtapaDaTrilha Diferenca(SituacaoDaConciliacao s, bool confirmado)
    {
        if (!confirmado) return new("diferenca", "Explicar a diferença", EstadoDaEtapa.Pendente);
        var p = s.Painel!;
        if (p.Diferenca == 0 && p.SemPar == 0) return new("diferenca", "Explicar a diferença", EstadoDaEtapa.Feita, "sem diferença");
        return new("diferenca", "Explicar a diferença", EstadoDaEtapa.Espera, Formato.Dinheiro(p.Diferenca), PrecisaDeVoce,
            p.SemPar > 0 ? new AcaoDaEtapa(VerSemPar, p.SemPar == 1 ? "Ver a linha sem par" : $"Ver as {p.SemPar} sem par") : null);
    }
}
