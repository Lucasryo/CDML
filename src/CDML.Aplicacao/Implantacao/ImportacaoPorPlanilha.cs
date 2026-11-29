using System.Globalization;
using System.Text;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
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
/// <param name="Substitui">Pronta que fecha o preço de hoje (a prévia mostra "Substitui"); a frase está no motivo.</param>
public sealed record LinhaLida(int Numero, string Resumo, SituacaoDaLinha Situacao, string? Motivo, bool Substitui = false);

/// <summary>A prévia: o que vai entrar, o que já existe e o que tem erro. Nada foi gravado.</summary>
public sealed record PreviaDaPlanilha(IReadOnlyList<LinhaLida> Linhas, IReadOnlyList<string> ColunasQueFaltam)
{
    /// <summary>v91: os cadastros que a carga cria antes dos preços (especialidades, exames, procedimentos, convênios), uma frase por grupo.</summary>
    public IReadOnlyList<string> Cadastros { get; init; } = [];

    /// <summary>
    /// v92 (dono): a planilha é da OUTRA aba ("precos": uma tabela de preços mandada em Pacientes; "pacientes": uma lista de
    /// pacientes mandada em Tabelas de preço). Nada foi lido linha a linha; a tela oferece abrir o mesmo arquivo na aba certa.
    /// </summary>
    public string? OutraAba { get; init; }

    /// <summary>Prontas que fecham o preço de hoje (as "atualizadas").</summary>
    public int Substituem => Linhas.Count(l => l.Situacao == SituacaoDaLinha.Pronta && l.Substitui);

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
    IServicoDaTabelaDoParticular tabela, IServicoDeEspecialidades? especialidades = null, IServicoDaMarcacao? marcacao = null,
    IServicoDeConvenios? convenios = null, IServicoDePacotes? pacotes = null) : ServicoDoFinanceiro(dados, usuario, relogio), IImportacaoPorPlanilha
{
    public const int LinhasMaximas = 5000;

    public const string AbaDePacientes = "pacientes";
    public const string AbaDePrecos = "precos";

    /// <summary>v92: o cabeçalho é de tabela de preço (tipo, descrição e valor), mesmo que tenha uma coluna "nome".</summary>
    public static bool EhTabelaDePrecos(IReadOnlyList<string> cabecalho)
    {
        var mapa = Planilha.Mapear(Normal(cabecalho), ColunasDePreco);
        return ColunasObrigatoriasDePreco.All(mapa.ContainsKey);
    }

    /// <summary>v92: o cabeçalho é de lista de pacientes: o nome e mais um dado da pessoa (nascimento, CPF, telefone, e-mail ou sexo).</summary>
    public static bool EhListaDePacientes(IReadOnlyList<string> cabecalho)
    {
        var mapa = Planilha.Mapear(Normal(cabecalho), ColunasDePaciente);
        return mapa.ContainsKey("nome") && DadosDaPessoa.Any(mapa.ContainsKey);
    }

    /// <summary>O cabeçalho como o <see cref="Planilha.Ler"/> o entrega (sem acento, minúsculo): quem chama pode passar o da planilha crua.</summary>
    private static List<string> Normal(IReadOnlyList<string> cabecalho) => cabecalho.Select(c => Planilha.SemAcento(c).Trim().ToLowerInvariant()).ToList();

    private static readonly string[] DadosDaPessoa = ["nascimento", "cpf", "telefone", "email", "sexo"];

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
        // v91: a tabela (particular ou o nome do convênio), a especialidade, o exame ou procedimento, e o que a carga precisa para criar.
        ["tabela"] = ["tabela", "convenio", "tabela de"],
        ["especialidade"] = ["especialidade"],
        ["atendimento"] = ["atendimento", "exame ou procedimento", "procedimento ou sessao", "exame"],
        ["duracao"] = ["duracao", "duracao (min)", "minutos"],
        ["sessoes"] = ["sessoes", "numero de sessoes"],
        ["validade"] = ["validade", "validade (dias)", "validade em dias"],
        ["ans"] = ["ans", "registro ans"],
        // v92: "sim" exige o registro ANS; em branco, a coluna ans decide (preenchida = operadora; vazia = cartão ou assistência).
        ["operadora"] = ["operadora", "operadora ans", "e operadora ans"],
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
        return await GravarAsync(await LerPrecosAsync(planilha, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
    }

    // ───────── Pacientes ─────────

    private async Task<(PreviaDaPlanilha Previa, List<(LinhaLida Linha, DadosDoPaciente Dados)> Prontos)> LerPacientesAsync(string planilha, CancellationToken ct)
    {
        var (cabecalho, linhas) = Planilha.Ler(planilha);
        if (EhTabelaDePrecos(cabecalho))
        {
            return (new PreviaDaPlanilha([], []) { OutraAba = AbaDePrecos }, []);
        }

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

    // ───────── Tabela de preços (particular e convênio), com os cadastros que faltarem ─────────

    /// <summary>O que a linha pede: um preço (com o tipo) ou um pacote do catálogo.</summary>
    private sealed record ItemDaCarga(LinhaLida Linha, TipoDeAgendamento? Tipo, string? Codigo, string? Especialidade, string? Atendimento, string? Convenio,
        string Descricao, decimal Valor, DateOnly Desde, int Sessoes = 0, int Validade = 0)
    {
        public bool Pacote => Tipo is null;
    }

    /// <summary>Um tipo de atendimento (exame, procedimento ou sessão, tipo de consulta) que a carga cria.</summary>
    private sealed record AtendimentoNovo(string Nome, TipoDeAgendamento Natureza, string? Especialidade, int Duracao);

    /// <summary>"sim", "s", "x" ou "1": verdadeiro; "não", "nao", "n" ou "0": falso; vazio ou outra coisa: nulo (a coluna não decide).</summary>
    private static bool? Sim(string? texto) => NomesEquivalentes.Chave(texto) switch
    {
        "sim" or "s" or "x" or "1" or "verdadeiro" => true,
        "nao" or "n" or "0" or "falso" => false,
        _ => null,
    };

    /// <summary>O convênio que a carga cria. Sem <paramref name="Ans"/>: não é operadora ANS (cartão ou assistência, v92).</summary>
    private sealed record ConvenioNovo(string Nome, string? Ans);

    private sealed record PlanoDaCarga(PreviaDaPlanilha Previa, List<ItemDaCarga> Prontos, List<string> Especialidades, List<AtendimentoNovo> Atendimentos,
        List<ConvenioNovo> Convenios, Guid? CategoriaDoConvenio);

    /// <summary>Duração do atendimento criado pela carga quando a planilha não diz (a duração padrão da agenda).</summary>
    public const int DuracaoPadrao = 30;

    private sealed record TipoExistente(Guid Id, string Nome, TipoDeAgendamento Natureza);

    private async Task<PlanoDaCarga> LerPrecosAsync(string planilha, CancellationToken ct)
    {
        var (cabecalho, linhas) = Planilha.Ler(planilha);
        var mapa = Planilha.Mapear(cabecalho, ColunasDePreco);
        var faltam = ColunasObrigatoriasDePreco.Where(c => !mapa.ContainsKey(c)).ToList();
        if (faltam.Count > 0 && EhListaDePacientes(cabecalho))
        {
            return new PlanoDaCarga(new PreviaDaPlanilha([], faltam) { OutraAba = AbaDePacientes }, [], [], [], [], null);
        }

        if (faltam.Count > 0 || linhas.Count == 0)
        {
            return new PlanoDaCarga(new PreviaDaPlanilha([], faltam), [], [], [], [], null);
        }

        // Os cadastros de hoje, pelo nome equivalente (NomesEquivalentes): "Dermatologista" acha "Dermatologia".
        var especialidades = await Dados.ListarAsync(Dados.Ler<EspecialidadeDaClinica>().Select(e => e.Nome), ct).ConfigureAwait(false);
        var tipos = await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Select(t => new TipoExistente(t.Id, t.Nome, t.Natureza)), ct).ConfigureAwait(false);
        var convenios = await Dados.ListarAsync(
            from cv in Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Situacao != SituacaoDoConvenio.Encerrado)
            join cp in Dados.Ler<Contraparte>() on cv.ContraparteId equals cp.Id
            select new { cv.Id, cp.Nome, cv.CategoriaDeReceitaId }, ct).ConfigureAwait(false);
        var pacotes = await Dados.ListarAsync(Dados.Ler<PacoteDoCatalogo>().Where(p => p.EncerradoEm == null).Select(p => new { p.Nome, p.Sessoes, p.Preco }), ct).ConfigureAwait(false);
        Guid? categoria = convenios.Select(c => (Guid?)c.CategoriaDeReceitaId).FirstOrDefault()
            ?? await Dados.PrimeiroAsync(Dados.Ler<ConfiguracaoDoBalcao>().Where(c => c.Id == ConfiguracaoDoBalcao.IdUnico).Select(c => c.CategoriaDaReceitaId), ct).ConfigureAwait(false);

        // Os preços em vigor (sem profissional): o novo só entra depois do início do que está valendo; o mesmo valor fica igual.
        var emVigor = await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>().Where(p => p.ProfissionalId == null && p.VigenteAte == null), ct).ConfigureAwait(false);

        var novasEspecialidades = new List<string>();
        var novosAtendimentos = new List<AtendimentoNovo>();
        var novosConvenios = new List<ConvenioNovo>();
        var vistos = new HashSet<string>();
        var lidas = new List<LinhaLida>();
        var prontos = new List<ItemDaCarga>();
        foreach (var (numero, campos) in linhas)
        {
            string? Campo(string c) => Planilha.Valor(campos, mapa, c);
            var descricao = Campo("descricao")?.Trim();
            var tipoTexto = Campo("tipo");
            var pacote = NomesEquivalentes.Chave(tipoTexto) == NomesEquivalentes.Chave("pacote");
            var tipo = pacote ? null : Tipo(tipoTexto);
            var valor = Campo("valor") is { } v ? Planilha.Dinheiro(v) : null;
            var desde = Campo("desde") is { } d ? Planilha.Data(d) : Hoje;
            var codigo = Campo("codigo") is { } c ? Planilha.Digitos(c) : null;
            var tabela = Campo("tabela")?.Trim();
            var doConvenio = tabela is not null && !NomesEquivalentes.Iguais(tabela, "particular") && !NomesEquivalentes.Iguais(tabela, "normal");
            var resumo = $"{descricao ?? "(sem descrição)"}{(valor is { } vv ? $" · {vv.ToString("C", PtBr)}" : string.Empty)}{(doConvenio ? $" · {tabela}" : string.Empty)}";
            int? duracao = Campo("duracao") is { } du && int.TryParse(du, NumberStyles.Integer, PtBr, out var mins) ? mins : null;
            int? sessoes = Campo("sessoes") is { } se && int.TryParse(se, NumberStyles.Integer, PtBr, out var ns) ? ns : null;
            int? validade = Campo("validade") is { } va && int.TryParse(va, NumberStyles.Integer, PtBr, out var nv) ? nv : null;
            var erro = !pacote && tipo is null ? $"Tipo \"{tipoTexto}\": use consulta, retorno, exame, sessão ou pacote."
                : string.IsNullOrWhiteSpace(descricao) ? "Falta a descrição."
                : valor is not > 0 ? $"Valor \"{Campo("valor")}\" não é um valor (use 150,00)."
                : desde is null ? $"Data \"{Campo("desde")}\" não é uma data (use dd/mm/aaaa)."
                : codigo is { Length: < 6 or > 10 } ? $"Código \"{Campo("codigo")}\": de 6 a 10 números (TUSS tem 8), ou em branco para valer para todo o tipo."
                : Campo("duracao") is { } dt && duracao is not (>= 5 and <= 480) ? $"Duração \"{dt}\": de 5 a 480 minutos."
                : pacote && sessoes is not (>= 2 and <= PacoteDoCatalogo.SessoesMaximas) ? $"Pacote: diga quantas sessões (de 2 a {PacoteDoCatalogo.SessoesMaximas}) na coluna sessões."
                : pacote && validade is not (>= 1 and <= PacoteDoCatalogo.ValidadeMaximaEmDias) ? $"Pacote: diga a validade em dias (de 1 a {PacoteDoCatalogo.ValidadeMaximaEmDias}) na coluna validade."
                : pacote && doConvenio ? "Pacote é do particular: deixe a coluna tabela em branco."
                : null;
            if (erro is not null)
            {
                lidas.Add(new LinhaLida(numero, resumo, SituacaoDaLinha.Erro, erro));
                continue;
            }

            var cria = new List<string>();

            // O convênio: o que já existe, pelo nome equivalente; senão, a carga cria (pede o registro ANS, que é do convênio).
            string? convenio = null;
            Guid? convenioId = null;
            if (doConvenio)
            {
                var achado = convenios.FirstOrDefault(x => NomesEquivalentes.Iguais(x.Nome, tabela));
                var planejado = novosConvenios.FirstOrDefault(x => NomesEquivalentes.Iguais(x.Nome, tabela));
                if (achado is not null) (convenio, convenioId) = (achado.Nome, achado.Id);
                else if (planejado is not null) convenio = planejado.Nome;
                else
                {
                    // v92 (dono): sem ANS na planilha, o convênio nasce como "não é operadora ANS" (cartão ou assistência, sem guia).
                    // O registro só é exigido quando a planilha diz que é operadora, ou quando a coluna ans vem preenchida.
                    var ansEscrito = Campo("ans");
                    var ans = ansEscrito is { } an ? Planilha.Digitos(an) : null;
                    var operadora = Sim(Campo("operadora"));
                    var ehOperadora = operadora ?? ansEscrito is not null;
                    var semCadastro = ehOperadora && ans is not { Length: 6 }
                            ? $"O convênio {tabela} é operadora ANS: escreva o registro ANS (6 números) na coluna ans, ou cadastre-o em Convênios e preços. Se for cartão ou assistência, deixe ans em branco."
                        : categoria is null ? $"Para criar o convênio {tabela}, falta a categoria de receita: defina a do balcão em Tabela do particular › Contas do balcão."
                        : null;
                    if (semCadastro is not null)
                    {
                        lidas.Add(new LinhaLida(numero, resumo, SituacaoDaLinha.Erro, semCadastro));
                        continue;
                    }

                    novosConvenios.Add(new ConvenioNovo(tabela!, ehOperadora ? ans : null));
                    convenio = tabela;
                    cria.Add(ehOperadora ? $"o convênio {tabela}" : $"o convênio {tabela} (não é operadora ANS)");
                }
            }

            // A especialidade: a do cadastro com nome equivalente; senão, a carga cria com o nome da planilha.
            string? especialidade = null;
            if (Campo("especialidade") is { } esp)
            {
                especialidade = especialidades.FirstOrDefault(e => NomesEquivalentes.Iguais(e, esp))
                    ?? novasEspecialidades.FirstOrDefault(e => NomesEquivalentes.Iguais(e, esp));
                if (especialidade is null)
                {
                    especialidade = esp.Trim();
                    novasEspecialidades.Add(especialidade);
                    cria.Add($"a especialidade {especialidade}");
                }
            }

            // O atendimento (exame, procedimento ou sessão, tipo de consulta): o do cadastro, da mesma natureza; senão, a carga cria.
            var natureza = pacote ? TipoDeAgendamento.Sessao : tipo!.Value;
            string? atendimento = null;
            Guid? atendimentoId = null;
            if (Campo("atendimento") is { } atd)
            {
                var achado = tipos.FirstOrDefault(t => NomesEquivalentes.Iguais(t.Nome, atd));
                var planejado = novosAtendimentos.FirstOrDefault(t => NomesEquivalentes.Iguais(t.Nome, atd));
                var naturezaAchada = achado?.Natureza ?? planejado?.Natureza;
                if (naturezaAchada is { } na && !Compativeis(na, natureza))
                {
                    lidas.Add(new LinhaLida(numero, resumo, SituacaoDaLinha.Erro,
                        $"\"{achado?.Nome ?? planejado!.Nome}\" está no cadastro como {Agendamento.Rotulo(na).ToLowerInvariant()}: use o tipo {Agendamento.Rotulo(na).ToLowerInvariant()} nesta linha."));
                    continue;
                }

                if (achado is not null) (atendimento, atendimentoId) = (achado.Nome, achado.Id);
                else if (planejado is not null) atendimento = planejado.Nome;
                else
                {
                    atendimento = atd.Trim();
                    // Exame e sessão levam a especialidade no cadastro (a do preço é só da consulta).
                    novosAtendimentos.Add(new AtendimentoNovo(atendimento, natureza, especialidade, duracao ?? DuracaoPadrao));
                    cria.Add($"{NomeDaNatureza(natureza)} {atendimento}{(duracao is null ? $" ({DuracaoPadrao} min, a duração padrão)" : $" ({duracao} min)")}");
                }
            }

            if (pacote && atendimento is null)
            {
                lidas.Add(new LinhaLida(numero, resumo, SituacaoDaLinha.Erro, "Pacote: diga o procedimento ou sessão na coluna atendimento."));
                continue;
            }

            // Exame e sessão: a especialidade vai no cadastro do atendimento, não no preço (a mesma regra da Tabela do particular).
            var especialidadeDoPreco = natureza is TipoDeAgendamento.Exame or TipoDeAgendamento.Sessao ? null : especialidade;
            var chave = pacote ? $"pacote|{NomesEquivalentes.Chave(descricao)}"
                : $"{NomesEquivalentes.Chave(convenio)}|{tipo}|{codigo}|{NomesEquivalentes.Chave(especialidadeDoPreco)}|{NomesEquivalentes.Chave(atendimento)}";
            if (!vistos.Add(chave))
            {
                lidas.Add(new LinhaLida(numero, resumo, SituacaoDaLinha.JaExiste, "Repetido na planilha (mesmo atendimento na mesma tabela): fica a primeira linha."));
                continue;
            }

            var criaTexto = cria.Count == 0 ? null : $"Cria {string.Join(", ", cria)}.";
            if (pacote)
            {
                var existente = pacotes.FirstOrDefault(p => NomesEquivalentes.Iguais(p.Nome, descricao));
                if (existente is not null && existente.Preco == valor && existente.Sessoes == sessoes)
                {
                    lidas.Add(new LinhaLida(numero, resumo, SituacaoDaLinha.JaExiste, "Já está no catálogo com o mesmo preço e as mesmas sessões: fica igual."));
                    continue;
                }

                if (existente is not null)
                {
                    lidas.Add(new LinhaLida(numero, resumo, SituacaoDaLinha.Erro,
                        $"Já há o pacote {existente.Nome} no catálogo ({existente.Sessoes} sessões por {existente.Preco.ToString("C", PtBr)}): tire-o do catálogo em Vendas e pacotes antes de carregar o novo."));
                    continue;
                }

                var linhaDoPacote = new LinhaLida(numero, resumo, SituacaoDaLinha.Pronta,
                    $"{sessoes} sessões, {PacoteDoCatalogo.ValorPorSessao(valor!.Value, sessoes!.Value).ToString("C", PtBr)} por sessão. {criaTexto}".Trim());
                lidas.Add(linhaDoPacote);
                prontos.Add(new ItemDaCarga(linhaDoPacote, null, codigo, null, atendimento, null, descricao!, valor.Value, desde!.Value, sessoes.Value, validade!.Value));
                continue;
            }

            // Com cadastro novo (atendimento ou convênio que a carga cria), não há preço em vigor para comparar.
            var cadastrosExistem = (atendimento is null || atendimentoId is not null) && (convenio is null || convenioId is not null);
            var atual = !cadastrosExistem ? null
                : emVigor.FirstOrDefault(p => p.ConvenioId == convenioId && p.Tipo == tipo && p.CodigoDoProcedimento == codigo
                    && string.Equals(p.Especialidade, especialidadeDoPreco, StringComparison.OrdinalIgnoreCase) && p.TipoDeAtendimentoId == atendimentoId);
            if (atual is not null && atual.Valor == valor)
            {
                lidas.Add(new LinhaLida(numero, resumo, SituacaoDaLinha.JaExiste, $"Já está na tabela com o mesmo preço desde {atual.VigenteDe:dd/MM/yyyy}: fica igual."));
                continue;
            }

            if (atual is not null && desde <= atual.VigenteDe)
            {
                lidas.Add(new LinhaLida(numero, resumo, SituacaoDaLinha.Erro,
                    $"Já há preço para este atendimento desde {atual.VigenteDe:dd/MM/yyyy}: na coluna \"desde\", use uma data depois dessa."));
                continue;
            }

            var motivo = atual is null ? criaTexto
                : $"Substitui o preço de {atual.Valor.ToString("C", PtBr)}, que vale até {desde!.Value.AddDays(-1):dd/MM/yyyy}.{(criaTexto is null ? null : " " + criaTexto)}";
            var linha = new LinhaLida(numero, resumo, SituacaoDaLinha.Pronta, motivo, atual is not null);
            lidas.Add(linha);
            prontos.Add(new ItemDaCarga(linha, tipo, codigo, especialidadeDoPreco, atendimento, convenio, descricao!, valor!.Value, desde!.Value));
        }

        var cadastros = new List<string>();
        if (novasEspecialidades.Count > 0) cadastros.Add($"Especialidades: {string.Join(", ", novasEspecialidades)}.");
        foreach (var g in novosAtendimentos.GroupBy(a => a.Natureza))
        {
            cadastros.Add($"{NomeDoGrupo(g.Key)}: {string.Join(", ", g.Select(a => a.Nome))}.");
        }

        if (novosConvenios.Count > 0)
        {
            cadastros.Add($"Convênios: {string.Join(", ", novosConvenios.Select(c => c.Ans is null ? $"{c.Nome} (não é operadora ANS)" : c.Nome))}.");
        }
        return new PlanoDaCarga(new PreviaDaPlanilha(lidas, []) { Cadastros = cadastros }, prontos, novasEspecialidades, novosAtendimentos, novosConvenios, categoria);
    }

    /// <summary>Grava o plano: primeiro os cadastros que faltam (convênio, especialidades, atendimentos), depois preços e pacotes, cada um pelo serviço de sempre.</summary>
    private async Task<ResultadoDaImportacao> GravarAsync(PlanoDaCarga plano, CancellationToken ct)
    {
        var recusadas = new List<LinhaLida>();
        var falhas = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var c in plano.Convenios)
        {
            var r = convenios is null ? null
                : await convenios.CriarComCadastroAsync(c.Nome, null, new DadosDoConvenioDeFaturamento(Guid.Empty, c.Ans ?? string.Empty, plano.CategoriaDoConvenio!.Value,
                    EhOperadoraAns: c.Ans is not null), ct).ConfigureAwait(false);
            if (r is not { Sucesso: true }) falhas[$"c|{NomesEquivalentes.Chave(c.Nome)}"] = $"O convênio {c.Nome} não foi criado: {r?.Mensagem ?? "cadastro indisponível."}";
        }

        foreach (var e in plano.Especialidades)
        {
            var r = especialidades is null ? null : await especialidades.CriarAsync(new DadosDaEspecialidade(e, null, null), ct).ConfigureAwait(false);
            if (r is not { Sucesso: true }) falhas[$"e|{NomesEquivalentes.Chave(e)}"] = $"A especialidade {e} não foi criada: {r?.Mensagem ?? "cadastro indisponível."}";
        }

        foreach (var a in plano.Atendimentos)
        {
            var r = marcacao is null ? null
                : await marcacao.CriarTipoAsync(new DadosDoTipoDeAtendimento(a.Nome, a.Natureza, a.Duracao, a.Especialidade, null, null), ct).ConfigureAwait(false);
            if (r is not { Sucesso: true }) falhas[$"a|{NomesEquivalentes.Chave(a.Nome)}"] = $"{a.Nome} não foi criado: {r?.Mensagem ?? "cadastro indisponível."}";
        }

        // Os ids pelo nome, depois de criar (o que a carga criou e o que já existia).
        var tipos = await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Select(t => new { t.Id, t.Nome }), ct).ConfigureAwait(false);
        var cvs = await Dados.ListarAsync(
            from cv in Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Situacao != SituacaoDoConvenio.Encerrado)
            join cp in Dados.Ler<Contraparte>() on cv.ContraparteId equals cp.Id
            select new { cv.Id, cp.Nome }, ct).ConfigureAwait(false);
        var gravadas = 0;
        foreach (var item in plano.Prontos)
        {
            var falha = (item.Convenio is { } cn ? falhas.GetValueOrDefault($"c|{NomesEquivalentes.Chave(cn)}") : null)
                ?? (item.Especialidade is { } en ? falhas.GetValueOrDefault($"e|{NomesEquivalentes.Chave(en)}") : null)
                ?? (item.Atendimento is { } an ? falhas.GetValueOrDefault($"a|{NomesEquivalentes.Chave(an)}") : null);
            if (falha is not null)
            {
                recusadas.Add(item.Linha with { Situacao = SituacaoDaLinha.Erro, Motivo = falha });
                continue;
            }

            Guid? atendimentoId = item.Atendimento is { } nome ? tipos.FirstOrDefault(t => NomesEquivalentes.Iguais(t.Nome, nome))?.Id : null;
            Guid? convenioId = item.Convenio is { } nc ? cvs.FirstOrDefault(c => NomesEquivalentes.Iguais(c.Nome, nc))?.Id : null;
            Resultado<Guid> r;
            if (item.Pacote)
            {
                if (pacotes is null) { recusadas.Add(item.Linha with { Situacao = SituacaoDaLinha.Erro, Motivo = "Catálogo de pacotes indisponível." }); continue; }
                r = await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo(item.Descricao, TipoDeAgendamento.Sessao, item.Codigo, item.Sessoes, item.Valor, item.Validade, atendimentoId), ct)
                    .ConfigureAwait(false);
            }
            else
            {
                r = await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(item.Tipo!.Value, item.Codigo, null, item.Descricao, item.Valor, item.Desde,
                    item.Especialidade, atendimentoId, convenioId), ct).ConfigureAwait(false);
            }

            if (r.Sucesso) gravadas++;
            else recusadas.Add(item.Linha with { Situacao = SituacaoDaLinha.Erro, Motivo = r.Mensagem });
        }

        return new ResultadoDaImportacao(gravadas, [.. recusadas, .. plano.Previa.Linhas.Where(l => l.Situacao == SituacaoDaLinha.Erro)]);
    }

    /// <summary>A natureza do cadastro serve para o tipo da linha: consulta e retorno se aceitam; exame só exame; sessão (e pacote) só sessão.</summary>
    private static bool Compativeis(TipoDeAgendamento doCadastro, TipoDeAgendamento daLinha) =>
        Agendamento.EhConsulta(doCadastro) ? Agendamento.EhConsulta(daLinha) : doCadastro == daLinha;

    private static string NomeDaNatureza(TipoDeAgendamento n) => n switch
    {
        TipoDeAgendamento.Exame => "o exame",
        TipoDeAgendamento.Sessao => "o procedimento",
        TipoDeAgendamento.Retorno => "o tipo de retorno",
        _ => "o tipo de consulta",
    };

    private static string NomeDoGrupo(TipoDeAgendamento n) => n switch
    {
        TipoDeAgendamento.Exame => "Exames",
        TipoDeAgendamento.Sessao => "Procedimentos e sessões",
        TipoDeAgendamento.Retorno => "Tipos de retorno",
        _ => "Tipos de consulta",
    };

    private static TipoDeAgendamento? Tipo(string? t) => Planilha.SemAcento(t ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "consulta" => TipoDeAgendamento.Consulta,
        "retorno" => TipoDeAgendamento.Retorno,
        "exame" => TipoDeAgendamento.Exame,
        "sessao" or "procedimento" or "procedimento ou sessao" => TipoDeAgendamento.Sessao,
        _ => null,
    };
}

/// <summary>
/// v91 (dono): a regra de nomes equivalentes da carga. Ignora maiúsculas, acentos, pontuação e "de/da/do", e compara a raiz de cada
/// palavra sem o final de profissão ou de área: "Dermatologista" = "Dermatologia", "Clínico geral" = "Clínica geral",
/// "Psiquiatra" = "Psiquiatria", "Alergista" = "Alergologia", "Neuropsicólogo" = "Neuropsicologia". "Com PV" e "sem PV" continuam diferentes.
/// Uma regra, um lugar: a prévia e a gravação usam esta (NomesEquivalentesTests).
/// </summary>
public static class NomesEquivalentes
{
    // Do mais longo ao mais curto: o primeiro que couber sai.
    private static readonly string[] Finais =
        ["ologista", "ologia", "ologo", "ologa", "ogia", "oga", "ogo", "iatria", "iatra", "eutico", "eutica", "euta", "ista", "ia", "ico", "ica"];

    private static readonly HashSet<string> Ligacoes = ["de", "da", "do", "das", "dos"];

    public static string Chave(string? nome)
    {
        var limpo = new string(Planilha.SemAcento(nome ?? string.Empty).ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray());
        return string.Join(' ', limpo.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => !Ligacoes.Contains(p)).Select(Raiz));
    }

    public static bool Iguais(string? a, string? b) => Chave(a) is { Length: > 0 } ca && ca == Chave(b);

    private static string Raiz(string palavra)
    {
        foreach (var f in Finais)
        {
            if (palavra.Length - f.Length >= 2 && palavra.EndsWith(f, StringComparison.Ordinal))
            {
                return palavra[..^f.Length];
            }
        }

        return palavra;
    }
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
