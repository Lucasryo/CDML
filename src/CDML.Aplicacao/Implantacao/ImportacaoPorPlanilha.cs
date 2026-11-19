using System.Globalization;
using System.Text;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Implantacao;

public enum SituacaoDaLinha
{
    /// <summary>Pronta para importar.</summary>
    Pronta = 1,

    /// <summary>Já está no cadastro (mesmo CPF; ou mesmo nome e nascimento): não entra de novo.</summary>
    JaExiste = 2,

    /// <summary>Não dá para importar: a frase diz o que corrigir na planilha.</summary>
    Erro = 3,
}

/// <summary>Uma linha da planilha como o sistema a leu, antes de gravar.</summary>
/// <param name="Numero">A linha na planilha (a do cabeçalho é a 1).</param>
public sealed record LinhaLida(int Numero, string Resumo, SituacaoDaLinha Situacao, string? Motivo);

/// <summary>A prévia: o que vai entrar, o que já existe e o que tem erro. Nada foi gravado.</summary>
public sealed record PreviaDaPlanilha(IReadOnlyList<LinhaLida> Linhas, IReadOnlyList<string> ColunasQueFaltam)
{
    public int Prontas => Linhas.Count(l => l.Situacao == SituacaoDaLinha.Pronta);

    public int JaExistem => Linhas.Count(l => l.Situacao == SituacaoDaLinha.JaExiste);

    public int ComErro => Linhas.Count(l => l.Situacao == SituacaoDaLinha.Erro);
}

/// <summary>O que a importação gravou. Cada linha passa pelo serviço de sempre (a mesma regra da tela de cadastro).</summary>
public sealed record ResultadoDaImportacao(int Gravadas, IReadOnlyList<LinhaLida> Recusadas);

public interface IImportacaoPorPlanilha
{
    /// <summary>Recepcao.CadastrarPaciente. Lê a planilha de pacientes e diz, linha a linha, o que vai entrar. Nada grava.</summary>
    Task<PreviaDaPlanilha> PreverPacientesAsync(string planilha, CancellationToken ct = default);

    /// <summary>Grava as linhas prontas, uma a uma, pelo cadastro de pacientes. Linha recusada pelo serviço volta com a frase.</summary>
    Task<ResultadoDaImportacao> ImportarPacientesAsync(string planilha, CancellationToken ct = default);

    /// <summary>Particular.ConfigurarTabela. Lê a planilha de preços do particular. Nada grava.</summary>
    Task<PreviaDaPlanilha> PreverPrecosAsync(string planilha, CancellationToken ct = default);

    /// <summary>Grava os preços prontos pela tabela do particular (preço novo fecha o anterior, como na tela).</summary>
    Task<ResultadoDaImportacao> ImportarPrecosAsync(string planilha, CancellationToken ct = default);
}

/// <summary>
/// A importação por planilha da implantação: a clínica traz os pacientes e a tabela de preços do sistema antigo. A planilha é
/// CSV (o Excel salva "CSV (separado por vírgulas)", que em português usa ";"), com cabeçalho; as colunas podem vir em
/// qualquer ordem e com ou sem acento. Primeiro a prévia, depois a gravação, linha a linha, pelos serviços de sempre: a
/// regra do cadastro mora num lugar só.
/// </summary>
public sealed class ImportacaoPorPlanilha(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IServicoDePacientes pacientes,
    IServicoDaTabelaDoParticular tabela) : ServicoDoFinanceiro(dados, usuario, relogio), IImportacaoPorPlanilha
{
    public const int LinhasMaximas = 5000;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly Dictionary<string, string[]> ColunasDePaciente = new()
    {
        ["nome"] = ["nome", "nome completo", "paciente"],
        ["nascimento"] = ["nascimento", "data de nascimento", "data nascimento", "dt nascimento"],
        ["cpf"] = ["cpf"],
        ["telefone"] = ["telefone", "celular", "fone", "whatsapp"],
        ["email"] = ["email", "e-mail"],
        ["sexo"] = ["sexo"],
        ["responsavel"] = ["responsavel", "nome do responsavel"],
        ["cpf do responsavel"] = ["cpf do responsavel", "cpf responsavel"],
    };

    private static readonly string[] ColunasObrigatoriasDePreco = ["tipo", "descricao", "valor"];

    private static readonly Dictionary<string, string[]> ColunasDePreco = new()
    {
        ["tipo"] = ["tipo", "tipo de atendimento"],
        ["descricao"] = ["descricao", "procedimento", "nome"],
        ["valor"] = ["valor", "preco"],
        ["codigo"] = ["codigo", "codigo tuss", "tuss"],
        ["desde"] = ["desde", "vigente de", "vigencia", "a partir de"],
    };

    public async Task<PreviaDaPlanilha> PreverPacientesAsync(string planilha, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.CadastrarPaciente);
        return (await LerPacientesAsync(planilha, ct).ConfigureAwait(false)).Previa;
    }

    public async Task<ResultadoDaImportacao> ImportarPacientesAsync(string planilha, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.CadastrarPaciente);
        var (previa, prontos) = await LerPacientesAsync(planilha, ct).ConfigureAwait(false);
        var recusadas = new List<LinhaLida>();
        var gravadas = 0;
        foreach (var (linha, dadosDoPaciente) in prontos)
        {
            var r = await pacientes.CadastrarAsync(dadosDoPaciente, ct).ConfigureAwait(false);
            if (r.Sucesso) gravadas++;
            else recusadas.Add(linha with { Situacao = SituacaoDaLinha.Erro, Motivo = r.Mensagem });
        }

        return new ResultadoDaImportacao(gravadas, [.. recusadas, .. previa.Linhas.Where(l => l.Situacao == SituacaoDaLinha.Erro)]);
    }

    public async Task<PreviaDaPlanilha> PreverPrecosAsync(string planilha, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoParticular.ConfigurarTabelaDoParticular);
        return (await LerPrecosAsync(planilha, ct).ConfigureAwait(false)).Previa;
    }

    public async Task<ResultadoDaImportacao> ImportarPrecosAsync(string planilha, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoParticular.ConfigurarTabelaDoParticular);
        var (previa, prontos) = await LerPrecosAsync(planilha, ct).ConfigureAwait(false);
        var recusadas = new List<LinhaLida>();
        var gravadas = 0;
        foreach (var (linha, preco) in prontos)
        {
            var r = await tabela.IncluirPrecoAsync(preco, ct).ConfigureAwait(false);
            if (r.Sucesso) gravadas++;
            else recusadas.Add(linha with { Situacao = SituacaoDaLinha.Erro, Motivo = r.Mensagem });
        }

        return new ResultadoDaImportacao(gravadas, [.. recusadas, .. previa.Linhas.Where(l => l.Situacao == SituacaoDaLinha.Erro)]);
    }

    // ───────── Pacientes ─────────

    private async Task<(PreviaDaPlanilha Previa, List<(LinhaLida Linha, DadosDoPaciente Dados)> Prontos)> LerPacientesAsync(string planilha, CancellationToken ct)
    {
        var (cabecalho, linhas) = Planilha.Ler(planilha);
        var mapa = Planilha.Mapear(cabecalho, ColunasDePaciente);
        var faltam = new List<string>();
        if (!mapa.ContainsKey("nome")) faltam.Add("nome");
        if (faltam.Count > 0 || linhas.Count == 0)
        {
            return (new PreviaDaPlanilha([], faltam), []);
        }

        // O que já está no cadastro: CPF e (nome, nascimento). Uma leitura para a planilha inteira, não uma por linha.
        var existentes = await Dados.ListarAsync(
            Dados.Ler<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Paciente).Select(c => c.Documento), ct).ConfigureAwait(false);
        var fichas = await Dados.ListarAsync(
            from c in Dados.Ler<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Paciente)
            join p in Dados.Ler<Paciente>() on c.Id equals p.Id
            where p.DataDeNascimento != null
            select new { c.Nome, p.DataDeNascimento }, ct).ConfigureAwait(false);
        var todosOsNomes = await Dados.ListarAsync(
            Dados.Ler<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Paciente).Select(c => c.Nome), ct).ConfigureAwait(false);
        var cpfs = existentes.Where(d => d != null).Select(d => d!).ToHashSet();
        var nomes = fichas.Select(f => Chave(f.Nome, f.DataDeNascimento)).ToHashSet();

        // Linha só com o nome (sem CPF e sem nascimento): o nome igual já basta para não entrar duas vezes (reimportar a mesma
        // planilha não duplica). Homônimo de verdade entra pela tela de cadastro, onde a pessoa confirma.
        var soNomes = todosOsNomes.Select(n => Chave(n, null)).ToHashSet();

        var lidas = new List<LinhaLida>();
        var prontos = new List<(LinhaLida, DadosDoPaciente)>();
        foreach (var (numero, campos) in linhas)
        {
            string? Campo(string c) => Planilha.Valor(campos, mapa, c);
            var nome = Campo("nome");
            var resumo = nome ?? "(sem nome)";
            string? Erro()
            {
                if (string.IsNullOrWhiteSpace(nome)) return "Falta o nome.";
                if (Campo("nascimento") is { } n && Planilha.Data(n) is null) return $"Nascimento \"{n}\" não é uma data (use dd/mm/aaaa).";
                if (Campo("cpf") is { } c && (Planilha.Digitos(c) is not { Length: 11 } d || !DocumentoFiscal.CpfValido(d))) return $"CPF \"{c}\" inválido.";
                if (Campo("sexo") is { } s && Sexo(s) is null) return $"Sexo \"{s}\": use F, M ou deixe em branco.";
                return null;
            }

            if (Erro() is { } erro)
            {
                lidas.Add(new LinhaLida(numero, resumo, SituacaoDaLinha.Erro, erro));
                continue;
            }

            var nascimento = Campo("nascimento") is { } nn ? Planilha.Data(nn) : null;
            var cpf = Campo("cpf") is { } cc ? Planilha.Digitos(cc) : null;
            resumo = $"{nome}{(nascimento is { } d2 ? $" · {d2:dd/MM/yyyy}" : string.Empty)}{(cpf is not null ? " · CPF informado" : string.Empty)}";
            var nomeNovo = soNomes.Add(Chave(nome!, null));
            var repetida = (cpf is not null && !cpfs.Add(cpf))
                || (nascimento is not null && !nomes.Add(Chave(nome!, nascimento)))
                || (cpf is null && nascimento is null && !nomeNovo);
            if (repetida)
            {
                lidas.Add(new LinhaLida(numero, resumo, SituacaoDaLinha.JaExiste, "Já está no cadastro (ou repetido na planilha)."));
                continue;
            }

            var linha = new LinhaLida(numero, resumo, SituacaoDaLinha.Pronta, null);
            lidas.Add(linha);
            prontos.Add((linha, new DadosDoPaciente(nome!.Trim(), null, nascimento, cpf, Sexo(Campo("sexo")) ?? SexoDoPaciente.NaoInformado, Campo("telefone"), null,
                Campo("email"), null, false, false, false, null, Campo("responsavel"), null, null, Campo("cpf do responsavel") is { } cr ? Planilha.Digitos(cr) : null,
                "Importado da planilha na implantação", ConfirmarHomonimo: true)));
        }

        return (new PreviaDaPlanilha(lidas, []), prontos);
    }

    private static string Chave(string nome, DateOnly? nascimento) => $"{Planilha.SemAcento(nome).Trim().ToLowerInvariant()}|{nascimento:yyyyMMdd}";

    private static SexoDoPaciente? Sexo(string? s) => Planilha.SemAcento(s ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "" => SexoDoPaciente.NaoInformado,
        "f" or "feminino" => SexoDoPaciente.Feminino,
        "m" or "masculino" => SexoDoPaciente.Masculino,
        _ => null,
    };

    // ───────── Tabela do particular ─────────

    private async Task<(PreviaDaPlanilha Previa, List<(LinhaLida Linha, NovoPrecoDoParticular Preco)> Prontos)> LerPrecosAsync(string planilha, CancellationToken ct)
    {
        var (cabecalho, linhas) = Planilha.Ler(planilha);
        var mapa = Planilha.Mapear(cabecalho, ColunasDePreco);
        var faltam = ColunasObrigatoriasDePreco.Where(c => !mapa.ContainsKey(c)).ToList();
        if (faltam.Count > 0 || linhas.Count == 0)
        {
            return (new PreviaDaPlanilha([], faltam), []);
        }

        // Os preços em vigor da tabela geral (sem profissional): o novo só entra depois do início do que está valendo, e a
        // prévia já diz isso (a mesma regra do PrecoDoParticular.EncerrarAntesDe), em vez de "Entra" e depois recusar.
        var emVigor = await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>()
            .Where(p => p.ProfissionalId == null && p.VigenteAte == null)
            .Select(p => new { p.Tipo, p.CodigoDoProcedimento, p.VigenteDe, p.Valor }), ct).ConfigureAwait(false);
        var vistos = new HashSet<string>();
        var lidas = new List<LinhaLida>();
        var prontos = new List<(LinhaLida, NovoPrecoDoParticular)>();
        foreach (var (numero, campos) in linhas)
        {
            string? Campo(string c) => Planilha.Valor(campos, mapa, c);
            var descricao = Campo("descricao");
            var tipo = Tipo(Campo("tipo"));
            var valor = Campo("valor") is { } v ? Planilha.Dinheiro(v) : null;
            var desde = Campo("desde") is { } d ? Planilha.Data(d) : Hoje;
            var codigo = Campo("codigo") is { } c ? Planilha.Digitos(c) : null;
            var resumo = $"{descricao ?? "(sem descrição)"}{(valor is { } vv ? $" · {vv.ToString("C", PtBr)}" : string.Empty)}";
            var erro = tipo is null ? $"Tipo \"{Campo("tipo")}\": use consulta, retorno ou exame."
                : string.IsNullOrWhiteSpace(descricao) ? "Falta a descrição."
                : valor is not > 0 ? $"Valor \"{Campo("valor")}\" não é um valor (use 150,00)."
                : desde is null ? $"Data \"{Campo("desde")}\" não é uma data (use dd/mm/aaaa)."
                : codigo is { Length: < 6 or > 10 } ? $"Código \"{Campo("codigo")}\": de 6 a 10 números (TUSS tem 8), ou em branco para valer para todo o tipo."
                : null;
            if (erro is not null)
            {
                lidas.Add(new LinhaLida(numero, resumo, SituacaoDaLinha.Erro, erro));
                continue;
            }

            if (!vistos.Add($"{tipo}|{codigo}"))
            {
                lidas.Add(new LinhaLida(numero, resumo, SituacaoDaLinha.JaExiste, "Repetido na planilha (mesmo tipo e código): fica a primeira linha."));
                continue;
            }

            var atual = emVigor.FirstOrDefault(p => p.Tipo == tipo && p.CodigoDoProcedimento == codigo);
            if (atual is not null && desde <= atual.VigenteDe)
            {
                lidas.Add(new LinhaLida(numero, resumo, SituacaoDaLinha.Erro,
                    $"Já há preço para este atendimento desde {atual.VigenteDe:dd/MM/yyyy}: na coluna \"desde\", use uma data depois dessa."));
                continue;
            }

            var linha = new LinhaLida(numero, resumo, SituacaoDaLinha.Pronta,
                atual is null ? null : $"Substitui o preço de {atual.Valor.ToString("C", PtBr)}, que vale até {desde!.Value.AddDays(-1):dd/MM/yyyy}.");
            lidas.Add(linha);
            prontos.Add((linha, new NovoPrecoDoParticular(tipo!.Value, codigo, null, descricao!.Trim(), valor!.Value, desde!.Value)));
        }

        return (new PreviaDaPlanilha(lidas, []), prontos);
    }

    private static TipoDeAgendamento? Tipo(string? t) => Planilha.SemAcento(t ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "consulta" => TipoDeAgendamento.Consulta,
        "retorno" => TipoDeAgendamento.Retorno,
        "exame" => TipoDeAgendamento.Exame,
        _ => null,
    };
}

/// <summary>Ler a planilha CSV: separador ";" ou "," (o que aparecer no cabeçalho), aspas, cabeçalho sem acento nem caixa.</summary>
public static class Planilha
{
    private static readonly string[] FormatosDeData = ["dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "dd-MM-yyyy"];

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static (IReadOnlyList<string> Cabecalho, IReadOnlyList<(int Numero, IReadOnlyList<string> Campos)> Linhas) Ler(string? texto)
    {
        var linhas = (texto ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var primeira = Array.FindIndex(linhas, l => l.Trim().Length > 0);
        if (primeira < 0)
        {
            return ([], []);
        }

        var cabecalhoBruto = linhas[primeira].TrimStart('﻿');
        var separador = cabecalhoBruto.Count(c => c == ';') >= cabecalhoBruto.Count(c => c == ',') ? ';' : ',';
        var cabecalho = Campos(cabecalhoBruto, separador).Select(c => SemAcento(c).Trim().ToLowerInvariant()).ToList();
        var dados = new List<(int, IReadOnlyList<string>)>();
        for (var i = primeira + 1; i < linhas.Length && dados.Count < ImportacaoPorPlanilha.LinhasMaximas; i++)
        {
            if (linhas[i].Trim().Length > 0)
            {
                dados.Add((i + 1, Campos(linhas[i], separador)));
            }
        }

        return (cabecalho, dados);
    }

    public static Dictionary<string, int> Mapear(IReadOnlyList<string> cabecalho, Dictionary<string, string[]> sinonimos)
    {
        ArgumentNullException.ThrowIfNull(cabecalho);
        ArgumentNullException.ThrowIfNull(sinonimos);
        var mapa = new Dictionary<string, int>();
        foreach (var (coluna, nomes) in sinonimos)
        {
            var i = cabecalho.ToList().FindIndex(c => nomes.Contains(c));
            if (i >= 0) mapa[coluna] = i;
        }

        return mapa;
    }

    public static string? Valor(IReadOnlyList<string> campos, Dictionary<string, int> mapa, string coluna)
    {
        ArgumentNullException.ThrowIfNull(campos);
        ArgumentNullException.ThrowIfNull(mapa);
        return mapa.TryGetValue(coluna, out var i) && i < campos.Count && campos[i].Trim() is { Length: > 0 } v ? v : null;
    }

    public static DateOnly? Data(string texto) =>
        DateOnly.TryParseExact(texto.Trim(), FormatosDeData, PtBr, DateTimeStyles.None, out var d) ? d : null;

    public static decimal? Dinheiro(string texto)
    {
        var t = texto.Replace("R$", string.Empty, StringComparison.Ordinal).Trim();
        return decimal.TryParse(t, NumberStyles.Number, PtBr, out var v) ? Math.Round(v, 2) : null;
    }

    public static string? Digitos(string texto)
    {
        var d = new string(texto.Where(char.IsAsciiDigit).ToArray());
        return d.Length == 0 ? null : d;
    }

    public static string SemAcento(string texto) =>
        new string(texto.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());

    private static List<string> Campos(string linha, char separador)
    {
        var campos = new List<string>();
        var atual = new StringBuilder();
        var aspas = false;
        for (var i = 0; i < linha.Length; i++)
        {
            var c = linha[i];
            if (c == '"')
            {
                if (aspas && i + 1 < linha.Length && linha[i + 1] == '"') { atual.Append('"'); i++; }
                else aspas = !aspas;
            }
            else if (c == separador && !aspas) { campos.Add(atual.ToString()); atual.Clear(); }
            else atual.Append(c);
        }

        campos.Add(atual.ToString());
        return campos;
    }
}
