using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>
/// Onde o atendimento acontece. Hoje só na clínica: os exames em parceria saíram do sistema (dono, 22/11/2026,
/// docs/decisoes/remocao-triagem-e-exames-em-parceria.md). O 1 fica porque a coluna guarda o número dos tipos antigos.
/// </summary>
public enum LocalDoAtendimento
{
    NaClinica = 0,
    EmParceria = 1,
}

/// <summary>
/// Um tipo de atendimento do cadastro da clínica (consulta, retorno, exame de ultrassom, sessão de psicologia…): a duração
/// própria, como vai para a guia (<see cref="Natureza"/>), a especialidade que o atende (opcional, para achar horário) e as
/// instruções de preparo que a recepção lê ao paciente. Nunca dado clínico do paciente: é texto da clínica, igual para todos.
/// Nada se apaga: o tipo que sai de uso é desativado (os agendamentos antigos continuam apontando para ele).
/// </summary>
public sealed class TipoDeAtendimentoDaAgenda
{
    public const int NomeMaximo = 80;
    public const int EspecialidadeMaxima = 120;
    public const int PreparoMaximo = 1000;
    private TipoDeAtendimentoDaAgenda()
    {
        Nome = string.Empty;
        CriadoPorNome = string.Empty;
        ConveniosParceiros = [];
    }

    public Guid Id { get; private set; }

    public string Nome { get; private set; }

    /// <summary>Como o atendimento vai para o faturamento: consulta e retorno viram guia de consulta; exame, guia SP/SADT.</summary>
    public TipoDeAgendamento Natureza { get; private set; }

    public int DuracaoEmMinutos { get; private set; }

    /// <summary>A especialidade que atende este tipo (achar horário procura entre os profissionais dela). Nula: qualquer uma.</summary>
    public string? Especialidade { get; private set; }

    /// <summary>Código TUSS que vai na guia. Nulo: na consulta, o da agenda do profissional; no exame, o faturamento escolhe.</summary>
    public string? CodigoDoProcedimento { get; private set; }

    /// <summary>O que a recepção lê ao paciente ao marcar (jejum, roupa, exames a trazer). Texto da clínica, igual para todos.</summary>
    public string? InstrucoesDePreparo { get; private set; }

    /// <summary>
    /// Só o tipo antigo pode estar fora da clínica (o antigo exame em parceria, que saiu do sistema em 22/11/2026). O código não
    /// grava mais esta coluna: o tipo novo nasce na clínica.
    /// </summary>
    public LocalDoAtendimento Local { get; private set; }

    /// <summary>Coluna dos antigos convênios parceiros: o código não lê nem grava mais (a tabela só acrescenta).</summary>
    public Guid[] ConveniosParceiros { get; private set; }

    /// <summary>
    /// O antigo exame em parceria: fica fora das listas e das escolhas (agenda, cadastro, pedido de exame) e não se marca.
    /// </summary>
    public bool ForaDoSistema => Local == LocalDoAtendimento.EmParceria;

    /// <summary>A recusa de marcar ou pedir um tipo antigo que estava em parceria (a função saiu do sistema).</summary>
    public static string FraseForaDoSistema(string nome) =>
        $"{nome} não é mais oferecido: era um exame feito fora da clínica. Escolha outro tipo de atendimento.";

    public bool Ativo { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public string CriadoPorNome { get; private set; }

    public DateTimeOffset? AlteradoEm { get; private set; }

    public string? AlteradoPorNome { get; private set; }

    public static TipoDeAtendimentoDaAgenda Criar(string? nome, TipoDeAgendamento natureza, int duracaoEmMinutos, string? especialidade, string? codigo,
        string? preparo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var t = new TipoDeAtendimentoDaAgenda { Id = Guid.NewGuid(), Ativo = true, CriadoEm = agora, CriadoPorNome = autor.Nome };
        t.Definir(nome, natureza, duracaoEmMinutos, especialidade, codigo, preparo);
        return t;
    }

    /// <summary>Muda o cadastro. O que já foi marcado guarda a duração com que foi marcado. Onde é feito vai sempre explícito (nunca volta à clínica por esquecimento).</summary>
    public void Alterar(string? nome, TipoDeAgendamento natureza, int duracaoEmMinutos, string? especialidade, string? codigo, string? preparo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        Definir(nome, natureza, duracaoEmMinutos, especialidade, codigo, preparo);
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

    /// <summary>v95 (dono: "retirar todo vínculo de especialidade"): a limpeza tira o texto da especialidade do tipo. O resto fica.</summary>
    public void TirarEspecialidade(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        Especialidade = null;
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

    public void Desativar(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Ativo)
        {
            throw new RegraVioladaException("Este tipo de atendimento já está desativado.", "tipo");
        }

        Ativo = false;
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

    public void Reativar(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        Ativo = true;
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

    /// <summary>
    /// Onde o exame aparece no mapa do corpo (chave de <see cref="Consultorio.RegioesDoCorpo"/>; nula: fora do mapa). Cadastro da
    /// clínica, não código: o eco liga ao coração, o Doppler às carótidas (dono, fase 2 do mapa, 20/11/2026).
    /// </summary>
    public string? RegiaoDoCorpo { get; private set; }

    /// <summary>A medida em número que o exame dá, para a série no tempo ("FE", "Glicemia"). Nula: o exame é só texto.</summary>
    public string? MedidaDaSerie { get; private set; }

    public string? UnidadeDaSerie { get; private set; }

    /// <summary>A linha de referência do gráfico (54 na FE, 99 na glicemia de jejum).</summary>
    public decimal? ReferenciaDaSerie { get; private set; }

    /// <summary>Verdadeiro: a referência é o mínimo (abaixo dela é alterado, como a FE); falso: é o máximo (acima é alterado).</summary>
    public bool ReferenciaEhMinima { get; private set; }

    public const int MedidaMaxima = 40;
    public const int UnidadeMaxima = 16;

    /// <summary>Liga o exame a uma região do mapa do corpo e, quando dá número, à série com a linha de referência.</summary>
    public void DefinirNoMapa(string? regiao, string? medida, string? unidade, decimal? referencia, bool referenciaEhMinima, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var erros = new List<ErroDeCampo>();
        // "corpo": o exame sistêmico (glicemia, hemograma), que aparece no "Corpo inteiro" e não num órgão.
        var chave = regiao?.Trim();
        var r = string.IsNullOrEmpty(chave) ? null : chave == Consultorio.RegioesDoCorpo.Corpo ? chave : Consultorio.RegioesDoCorpo.Achar(chave)?.Chave;
        if (!string.IsNullOrWhiteSpace(regiao) && r is null) erros.Add(new ErroDeCampo("regiaoDoCorpo", "Escolha uma região do mapa do corpo."));
        var m = medida?.Trim();
        var u = unidade?.Trim();
        if (m is { Length: > MedidaMaxima }) erros.Add(new ErroDeCampo("medidaDaSerie", $"A medida tem até {MedidaMaxima} caracteres."));
        if (u is { Length: > UnidadeMaxima }) erros.Add(new ErroDeCampo("unidadeDaSerie", $"A unidade tem até {UnidadeMaxima} caracteres."));
        if (string.IsNullOrEmpty(m) && (referencia is not null || !string.IsNullOrEmpty(u))) erros.Add(new ErroDeCampo("medidaDaSerie", "Diga a medida (ex.: FE) antes da unidade e da referência."));
        if (!string.IsNullOrEmpty(m) && r is null) erros.Add(new ErroDeCampo("regiaoDoCorpo", "A série aparece no órgão: escolha a região do corpo."));
        if (erros.Count > 0) throw new RegrasVioladasException(erros);
        RegiaoDoCorpo = r;
        MedidaDaSerie = string.IsNullOrEmpty(m) ? null : m;
        UnidadeDaSerie = string.IsNullOrEmpty(m) || string.IsNullOrEmpty(u) ? null : u;
        ReferenciaDaSerie = string.IsNullOrEmpty(m) ? null : referencia;
        ReferenciaEhMinima = !string.IsNullOrEmpty(m) && referencia is not null && referenciaEhMinima;
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

    /// <summary>A especialidade foi renomeada no cadastro: o tipo passa a guardar o nome novo (no mesmo salvamento da renomeação).</summary>
    public void RenomearEspecialidade(string novoNome) => Especialidade = novoNome;

    /// <summary>O nome vazio: no cadastro "Procedimentos e sessões" (natureza Sessão), a frase fala de procedimento (QA de design v91).</summary>
    public static string FraseDoNomeVazio(TipoDeAgendamento natureza) => natureza == TipoDeAgendamento.Sessao
        ? "Dê um nome ao procedimento ou sessão (por exemplo: Infiltração)."
        : "Dê um nome ao tipo (por exemplo: Consulta, Retorno, Sessão de psicologia).";

    private void Definir(string? nome, TipoDeAgendamento natureza, int duracaoEmMinutos, string? especialidade, string? codigo, string? preparo)
    {
        var n = (nome ?? string.Empty).Trim();
        if (n.Length == 0)
        {
            throw new RegraVioladaException(FraseDoNomeVazio(natureza), "nome");
        }

        if (n.Length > NomeMaximo)
        {
            throw new RegraVioladaException($"O nome passa de {NomeMaximo} caracteres: resuma.", "nome");
        }

        if (!Enum.IsDefined(natureza))
        {
            throw new RegraVioladaException("Escolha como vai para a guia: consulta, retorno, exame ou sessão.", "natureza");
        }

        if (duracaoEmMinutos is < AgendaDoProfissional.DuracaoMinima or > AgendaDoProfissional.DuracaoMaxima || duracaoEmMinutos % 5 != 0)
        {
            throw new RegraVioladaException($"A duração vai de {AgendaDoProfissional.DuracaoMinima} a {AgendaDoProfissional.DuracaoMaxima} minutos, de 5 em 5.", "duracao");
        }

        var e = string.IsNullOrWhiteSpace(especialidade) ? null : especialidade.Trim();
        if (e?.Length > EspecialidadeMaxima)
        {
            throw new RegraVioladaException($"A especialidade passa de {EspecialidadeMaxima} caracteres.", "especialidade");
        }

        string? c = null;
        if (!string.IsNullOrWhiteSpace(codigo))
        {
            c = Faturamento.Procedimento.LimparCodigo(codigo);
            if (c.Length is < 8 or > 10)
            {
                throw new RegraVioladaException("O código do procedimento tem de 8 a 10 números (o código TUSS do convênio).", "procedimento");
            }
        }

        var p = string.IsNullOrWhiteSpace(preparo) ? null : preparo.Trim();
        if (p?.Length > PreparoMaximo)
        {
            throw new RegraVioladaException($"As instruções de preparo passam de {PreparoMaximo} caracteres: resuma.", "preparo");
        }

        Nome = n;
        Natureza = natureza;
        DuracaoEmMinutos = duracaoEmMinutos;
        Especialidade = e;
        CodigoDoProcedimento = c;
        InstrucoesDePreparo = p;
    }
}
