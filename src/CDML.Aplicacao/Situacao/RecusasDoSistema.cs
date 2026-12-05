using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;

namespace CDML.Aplicacao.Situacao;

/// <summary>Uma recusa vista, já reduzida ao que pode ser guardado (o modelo da frase, sem dado de pessoa).</summary>
public sealed record RecusaOuvida(DateOnly Dia, string Motivo, string Frase, string Campo, string Operacao, string Perfil, DateTimeOffset Quando);

/// <summary>Uma recusa pronta para gravar: a ouvida, a tela e a contagem somada na memória.</summary>
public sealed record RecusaVista(DateOnly Dia, string Assinatura, string Motivo, string Frase, string Campo, string Operacao, string Tela, string Perfil,
    long Vezes, DateTimeOffset PrimeiraVez, DateTimeOffset UltimaVez)
{
    public static RecusaVista De(RecusaOuvida r, string tela)
    {
        ArgumentNullException.ThrowIfNull(r);
        var chave = string.Join('\u001f', r.Motivo, r.Frase, r.Campo, r.Operacao, tela, r.Perfil);
        var assinatura = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(chave)));
        return new RecusaVista(r.Dia, assinatura, r.Motivo, r.Frase, r.Campo, r.Operacao, tela, r.Perfil, 1, r.Quando, r.Quando);
    }
}

/// <summary>Quem recebe as recusas (o servidor soma na memória e grava em lote; os testes, um falso).</summary>
public interface IOuvidoDasRecusas
{
    void Ouvir(RecusaOuvida recusa);
}

/// <summary>
/// v114 (Bloco 3i, recusas visíveis): toda recusa que o caso de uso devolve à tela (regra, permissão, mês fechado, conflito)
/// passa por aqui. O serviço base (<c>ServicoDoFinanceiro.ExecutarAsync</c>) não tem como receber um ouvido pelo construtor
/// (são dezenas de serviços), então o servidor liga o seu ao subir; o teste liga um só para o fluxo dele.
/// Nunca derruba a ação: o que estourar aqui fica aqui.
/// </summary>
public static partial class RecusasDoSistema
{
    private static readonly AsyncLocal<IOuvidoDasRecusas?> NesteFluxo = new();

    /// <summary>O ouvido do servidor (ligado ao subir).</summary>
    public static IOuvidoDasRecusas? Ouvido { get; set; }

    /// <summary>Só para teste: um ouvido que vale neste fluxo (não vê as recusas dos testes vizinhos).</summary>
    public static IDisposable OuvirNesteFluxo(IOuvidoDasRecusas ouvido)
    {
        var antes = NesteFluxo.Value;
        NesteFluxo.Value = ouvido;
        return new Desligar(() => NesteFluxo.Value = antes);
    }

    /// <summary>O nome que vai para "Motivo".</summary>
    public static string NomeDoMotivo(MotivoDaFalha? motivo) => motivo switch
    {
        MotivoDaFalha.SemPermissao => "Sem permissão",
        MotivoDaFalha.PeriodoFechado => "Mês fechado",
        MotivoDaFalha.NaoEncontrado => "Não encontrado",
        MotivoDaFalha.Conflito => "Conflito",
        _ => "Regra",
    };

    /// <summary>Registra a recusa de um resultado (uma por campo recusado). Sem ouvido ligado, nada.</summary>
    public static void Registrar(Resultado r, string operacao, IUsuarioAtual usuario, DateOnly dia, DateTimeOffset quando)
    {
        if (r is null || r.Sucesso || (NesteFluxo.Value ?? Ouvido) is not { } ouvido) return;
        try
        {
            var motivo = NomeDoMotivo(r.Motivo);
            var perfil = PerfilDe(usuario);
            if (r.Erros.Count > 0)
            {
                foreach (var e in r.Erros) ouvido.Ouvir(new RecusaOuvida(dia, motivo, ModeloDaFrase(e.Frase), e.Campo ?? string.Empty, operacao, perfil, quando));
            }
            else
            {
                ouvido.Ouvir(new RecusaOuvida(dia, motivo, ModeloDaFrase(r.Mensagem), r.Campo ?? string.Empty, operacao, perfil, quando));
            }
        }
#pragma warning disable CA1031 // Registrar nunca pode derrubar a ação que foi recusada.
        catch (Exception)
#pragma warning restore CA1031
        {
            // de propósito: sem subir
        }
    }

    /// <summary>Registra a leitura negada (a barreira de leitura lança para a tela; aqui só se conta).</summary>
    public static void RegistrarLeituraNegada(string frase, string operacao, IUsuarioAtual usuario, DateOnly dia, DateTimeOffset quando) =>
        Registrar(Resultado.Falha(frase, null, MotivoDaFalha.SemPermissao), operacao, usuario, dia, quando);

    private static string PerfilDe(IUsuarioAtual? usuario)
    {
        if (usuario is null) return "(sem sessão)";
        var perfil = usuario.Perfil;
        return string.IsNullOrWhiteSpace(perfil) ? usuario.Id is null ? "(sem sessão)" : "(sem perfil)" : perfil.Trim();
    }

    /// <summary>
    /// O modelo da frase: tira o que pode ser dado de alguém. Texto entre aspas vira "…", e-mail vira "…", número (valor, data,
    /// hora, CPF, telefone) vira "#", e palavra com maiúscula no meio da frase (nome de pessoa) vira "…", salvo as siglas e as
    /// palavras do próprio sistema (Master, Recepção, Particular…). Palavra toda em maiúsculas sai, salvo as siglas da lista
    /// fechada (CPF, TISS…). No início da frase, a palavra com maiúscula só sai quando a
    /// seguinte também tem (nome e sobrenome); um nome SOZINHO no início da frase fica (limite conhecido, declarado).
    /// Na dúvida, tira: perder uma palavra é melhor que guardar um nome.
    /// </summary>
    public static string ModeloDaFrase(string? frase)
    {
        if (string.IsNullOrWhiteSpace(frase)) return string.Empty;
        var t = Aspas().Replace(frase.Trim(), "\"…\"");
        t = Email().Replace(t, "…");
        t = Numero().Replace(t, "#");
        var antes = t;
        t = Palavra().Replace(antes, m => DoSistema.Contains(m.Value) || (InicioDeFrase(antes, m.Index) && !SeguidaDeNome(antes, m.Index + m.Length)) ? m.Value : "…");
        // Qualidade (v114, B1): nome em caixa alta ("MARIA SOUZA", como o legado importado grava) não é sigla. Só as siglas da
        // lista fechada ficam; qualquer outra palavra toda em maiúsculas sai.
        t = Maiusculas().Replace(t, m => Siglas.Contains(m.Value) ? m.Value : "…");
        t = NomesJuntos().Replace(t, "…");
        return t.Length <= Dominio.Situacao.RecusaDoDia.FraseMaxima ? t : t[..Dominio.Situacao.RecusaDoDia.FraseMaxima];
    }

    /// <summary>A palavra do início da frase seguida de outra com maiúscula ("Joana Teste já…") é nome: sai também.</summary>
    private static bool SeguidaDeNome(string t, int fim)
    {
        var resto = t.AsSpan(fim).TrimStart();
        foreach (var liga in (string[])["da ", "de ", "do ", "das ", "dos ", "e "])
        {
            if (resto.StartsWith(liga, StringComparison.Ordinal)) resto = resto[liga.Length..].TrimStart();
        }

        return resto.Length > 1 && char.IsUpper(resto[0]) && char.IsLower(resto[1]);
    }

    private static bool InicioDeFrase(string t, int i)
    {
        var j = i - 1;
        while (j >= 0 && char.IsWhiteSpace(t[j])) j--;
        return j < 0 || t[j] is '.' or '!' or '?' or ':' or '(' or '"' or '“' or '—' or ';';
    }

    /// <summary>Palavras com maiúscula que são do sistema, não de pessoa (seguem como estão).</summary>
    private static readonly HashSet<string> DoSistema = new(StringComparer.Ordinal)
    {
        "Master", "Gerente", "Gestor", "Gestora", "Gestão", "Recepção", "Consultório", "Financeiro", "Faturamento", "Agenda", "Particular", "Convênio",
        "Pix", "Cartão", "Dinheiro", "Boleto", "Caixa", "Chegou", "Atendido", "Agendado", "Confirmado", "Faltou", "Cancelado", "Em", "Atendimento",
        "Ajustar", "Trocar", "Receber", "Estornar", "Desfazer", "Salvar", "Recarregar", "Entrar", "Configuração", "Equipe", "Acessos", "Serviços",
        "Preços", "Tabela", "Guia", "Guias", "Repasse", "Repasses", "Meu", "Dia", "Pacientes", "Paciente", "Retorno", "Exames", "Documentos",
    };

    /// <summary>As siglas que ficam na frase (lista fechada; sigla nova entra aqui, com teste).</summary>
    private static readonly HashSet<string> Siglas = new(StringComparer.Ordinal)
    {
        "CPF", "CNPJ", "ANS", "TISS", "TUSS", "CID", "CRM", "CRO", "COREN", "RQE", "PIX", "RDO", "NFS", "NFSE", "UF", "PDF", "CSV", "ZIP", "XML", "OFX",
        "DICOM", "CEP", "RG", "SUS", "LGPD", "QR", "TEF", "DMED", "IR", "ISS", "OK",
    };

    /// <summary>Palavra toda em maiúsculas, com 2 letras ou mais.</summary>
    [GeneratedRegex(@"\b\p{Lu}{2,}\b")]
    private static partial Regex Maiusculas();

    [GeneratedRegex("\"[^\"]*\"|“[^”]*”|'[^']*'")]
    private static partial Regex Aspas();

    [GeneratedRegex(@"[\w.+-]+@[\w-]+(\.[\w-]+)+")]
    private static partial Regex Email();

    [GeneratedRegex(@"(R\$\s*)?\d[\d.,:/hH-]*\d|\d")]
    private static partial Regex Numero();

    /// <summary>Palavra que começa com maiúscula e segue com minúscula (as siglas, todas maiúsculas, ficam).</summary>
    [GeneratedRegex(@"\b\p{Lu}\p{Ll}[\p{L}'-]*")]
    private static partial Regex Palavra();

    /// <summary>"… da …", "… …": um nome inteiro vira um "…" só.</summary>
    [GeneratedRegex(@"…(\s+(da|de|do|das|dos|e)?\s*…)+")]
    private static partial Regex NomesJuntos();

    private sealed class Desligar(Action acao) : IDisposable
    {
        public void Dispose() => acao();
    }
}
