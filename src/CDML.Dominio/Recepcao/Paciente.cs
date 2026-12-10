using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>Sexo como o TISS e a ficha pedem. "Não informado" é resposta válida: a recepção não adivinha.</summary>
public enum SexoDoPaciente
{
    NaoInformado = 0,
    Feminino = 1,
    Masculino = 2
}

/// <summary>
/// A ficha do paciente na recepção, 1 para 1 com a <see cref="Contraparte"/> do tipo Paciente (mesmo Id): a pessoa é UMA só
/// para recepção, faturamento e financeiro. Na contraparte ficam o que os três usam (nome civil, CPF, telefone, e-mail,
/// endereço e o consentimento de comunicação); aqui, só o que a recepção precisa a mais (docs/decisoes/recepcao.md, com a
/// finalidade de cada campo). Nenhum dado clínico: a observação é administrativa.
/// </summary>
public sealed class Paciente
{
    public const int ObservacaoMaxima = 500;

    private Paciente()
    {
        CriadoPorNome = string.Empty;
    }

    /// <summary>O mesmo Id da contraparte do tipo Paciente.</summary>
    public Guid Id { get; private set; }

    /// <summary>Como a pessoa quer ser chamada (Decreto 8.727/2016). Quando há, é o nome que a tela mostra primeiro.</summary>
    public string? NomeSocial { get; private set; }

    public DateOnly? DataDeNascimento { get; private set; }

    public SexoDoPaciente Sexo { get; private set; }

    /// <summary>Um segundo telefone (recado, trabalho). O principal fica na contraparte.</summary>
    public string? TelefoneSecundario { get; private set; }

    /// <summary>Responsável pelo menor de idade (ou por quem não responde por si): obrigatório abaixo de 18 anos.</summary>
    public string? ResponsavelNome { get; private set; }

    public string? ResponsavelParentesco { get; private set; }

    public string? ResponsavelTelefone { get; private set; }

    /// <summary>CPF do responsável, só os 11 números.</summary>
    public string? ResponsavelCpf { get; private set; }

    /// <summary>Observação administrativa (prefere ser chamado pela manhã, precisa de cadeira de rodas). Nunca dado clínico.</summary>
    public string? ObservacaoAdministrativa { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public string CriadoPorNome { get; private set; }

    public DateTimeOffset? AlteradoEm { get; private set; }

    public string? AlteradoPorNome { get; private set; }

    /// <summary>
    /// Pré-cadastro rápido no balcão (nome, nascimento e telefone de quem chegou sem cadastro): a ficha fica "incompleta" até a
    /// recepção completá-la (qualquer alteração da ficha encerra o pré-cadastro).
    /// </summary>
    public bool PreCadastro { get; private set; }

    /// <summary>Cadastro duplicado que foi mesclado em outro (o que ficou): tudo dele passou para lá; este fica só como trilha.</summary>
    public Guid? MescladoNoId { get; private set; }

    public DateTimeOffset? MescladoEm { get; private set; }

    public string? MescladoPorNome { get; private set; }

    /// <summary>
    /// M7 (v118, "errei, e agora?"): a recepção, sem a permissão de mesclar, pede ao gerente que junte este cadastro com o duplicado
    /// (<see cref="MesclaPedidaComId"/>). O pedido fica até a mescla ou até alguém o retirar; o gerente vê em "Precisa de você".
    /// </summary>
    public DateTimeOffset? MesclaPedidaEm { get; private set; }

    public string? MesclaPedidaPorNome { get; private set; }

    /// <summary>O cadastro duplicado que a recepção apontou (o que sai na mescla).</summary>
    public Guid? MesclaPedidaComId { get; private set; }

    public string? MotivoDoPedidoDeMescla { get; private set; }

    /// <summary>Registra o pedido de mescla com o duplicado; um pedido novo substitui o anterior.</summary>
    public void PedirMescla(Guid duplicadoId, string motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (MescladoNoId is not null)
        {
            throw new RegraVioladaException("Este cadastro já foi mesclado em outro.", "paciente");
        }

        if (duplicadoId == Id)
        {
            throw new RegraVioladaException("Escolha dois cadastros diferentes.", "paciente");
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            throw new RegraVioladaException("Diga por que é a mesma pessoa.", "motivo");
        }

        MesclaPedidaComId = duplicadoId;
        MesclaPedidaEm = agora;
        MesclaPedidaPorNome = autor.Nome;
        MotivoDoPedidoDeMescla = motivo.Trim();
    }

    /// <summary>A mescla feita (ou o pedido retirado): o pedido sai da fila do gerente.</summary>
    public void EncerrarPedidoDeMescla()
    {
        MesclaPedidaComId = null;
        MesclaPedidaEm = null;
        MesclaPedidaPorNome = null;
        MotivoDoPedidoDeMescla = null;
    }

    /// <summary>O pré-cadastro rápido: a ficha nasce marcada como incompleta.</summary>
    public static Paciente PreCadastrar(Contraparte contraparte, FichaInformada ficha, DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        var p = Criar(contraparte, ficha, hoje, autor, agora);
        p.PreCadastro = true;
        return p;
    }

    /// <summary>
    /// Marca esta ficha como mesclada no cadastro que fica. As regras da mescla (não mesclar em si mesmo, CPFs diferentes,
    /// já mesclado) moram em quem chama: aqui só se registra quem, quando e para onde.
    /// </summary>
    public void MarcarMesclado(Guid ficaId, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (MescladoNoId is not null)
        {
            throw new RegraVioladaException("Este cadastro já foi mesclado em outro.", "paciente");
        }

        if (ficaId == Id)
        {
            throw new RegraVioladaException("Escolha dois cadastros diferentes.", "paciente");
        }

        MescladoNoId = ficaId;
        MescladoEm = agora;
        MescladoPorNome = autor.Nome;
    }

    /// <summary>A ficha nova da contraparte (que já precisa ser do tipo Paciente).</summary>
    public static Paciente Criar(Contraparte contraparte, FichaInformada ficha, DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(contraparte);
        ArgumentNullException.ThrowIfNull(autor);
        if (contraparte.Tipo != TipoDeContraparte.Paciente)
        {
            throw new RegraVioladaException($"{contraparte.Nome} não está cadastrado como paciente.", "paciente");
        }

        var p = new Paciente { Id = contraparte.Id, CriadoEm = agora, CriadoPorNome = autor.Nome };
        p.Aplicar(ficha, hoje);
        return p;
    }

    public void Alterar(FichaInformada ficha, DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        Aplicar(ficha, hoje);
        PreCadastro = false;
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

    /// <summary>O nome que a tela mostra: o social, quando há; senão o civil.</summary>
    public static string NomeParaChamar(string nomeCivil, string? nomeSocial) => string.IsNullOrWhiteSpace(nomeSocial) ? nomeCivil : nomeSocial;

    /// <summary>Idade em anos completos na data.</summary>
    public static int Idade(DateOnly nascimento, DateOnly data)
    {
        var idade = data.Year - nascimento.Year;
        return data < nascimento.AddYears(idade) ? idade - 1 : idade;
    }

    public static bool MenorDeIdade(DateOnly? nascimento, DateOnly hoje) => nascimento is { } n && n <= hoje && Idade(n, hoje) < 18;

    /// <summary>
    /// Todas as recusas da ficha de uma vez, cada uma com o seu campo (B8 da v13: antes, uma por clique). Vazia quando a ficha
    /// está boa. O nascimento no futuro não pede responsável: o erro é o ano, não a idade.
    /// </summary>
    public static IReadOnlyList<ErroDeCampo> ErrosDaFicha(FichaInformada f, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(f);
        var erros = new List<ErroDeCampo>();
        void Tentar(Action conferir)
        {
            try
            {
                conferir();
            }
            catch (RegraVioladaException e)
            {
                erros.Add(new ErroDeCampo(e.Campo ?? string.Empty, e.Message));
            }
        }

        if (f.DataDeNascimento is { } nascimento)
        {
            if (nascimento > hoje)
            {
                erros.Add(new ErroDeCampo("dataDeNascimento", "A data de nascimento não pode ser depois de hoje: confira o ano."));
            }
            else if (Idade(nascimento, hoje) > 130)
            {
                erros.Add(new ErroDeCampo("dataDeNascimento", "A data de nascimento passa de 130 anos: confira o ano."));
            }
        }

        Tentar(() => Limpo(f.NomeSocial, 200, "nomeSocial", "O nome social passa de 200 caracteres: abrevie."));
        Tentar(() => Telefone(f.TelefoneSecundario, "telefoneSecundario"));
        Tentar(() => Limpo(f.ResponsavelNome, 200, "responsavelNome", "O nome do responsável passa de 200 caracteres: abrevie."));
        if (MenorDeIdade(f.DataDeNascimento, hoje) && string.IsNullOrWhiteSpace(f.ResponsavelNome))
        {
            erros.Add(new ErroDeCampo("responsavelNome", "Paciente menor de idade: informe o nome do responsável."));
        }

        if (!string.IsNullOrWhiteSpace(f.ResponsavelCpf)
            && (!DocumentoFiscal.TentarLer(f.ResponsavelCpf, out var lido, out _) || lido!.Tipo != TipoDeDocumento.Cpf))
        {
            erros.Add(new ErroDeCampo("responsavelCpf", "CPF do responsável inválido: confira os 11 números."));
        }

        Tentar(() => Limpo(f.ResponsavelParentesco, 60, "responsavelParentesco", "O parentesco passa de 60 caracteres: abrevie."));
        Tentar(() => Telefone(f.ResponsavelTelefone, "responsavelTelefone"));
        Tentar(() => Limpo(f.ObservacaoAdministrativa, ObservacaoMaxima, "observacaoAdministrativa",
            $"A observação passa de {ObservacaoMaxima} caracteres: resuma (e nunca escreva dado clínico aqui)."));
        return erros;
    }

    private void Aplicar(FichaInformada f, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(f);
        if (ErrosDaFicha(f, hoje) is { Count: > 0 } erros)
        {
            throw new RegrasVioladasException(erros);
        }

        string? cpfDoResponsavel = null;
        if (!string.IsNullOrWhiteSpace(f.ResponsavelCpf) && DocumentoFiscal.TentarLer(f.ResponsavelCpf, out var lido, out _))
        {
            cpfDoResponsavel = lido!.Numero;
        }

        NomeSocial = Limpo(f.NomeSocial, 200, "nomeSocial", string.Empty);
        DataDeNascimento = f.DataDeNascimento;
        Sexo = f.Sexo;
        TelefoneSecundario = Telefone(f.TelefoneSecundario, "telefoneSecundario");
        ResponsavelNome = Limpo(f.ResponsavelNome, 200, "responsavelNome", string.Empty);
        ResponsavelParentesco = Limpo(f.ResponsavelParentesco, 60, "responsavelParentesco", string.Empty);
        ResponsavelTelefone = Telefone(f.ResponsavelTelefone, "responsavelTelefone");
        ResponsavelCpf = cpfDoResponsavel;
        ObservacaoAdministrativa = Limpo(f.ObservacaoAdministrativa, ObservacaoMaxima, "observacaoAdministrativa", string.Empty);
    }

    private static string? Limpo(string? texto, int maximo, string campo, string frase)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var t = texto.Trim();
        return t.Length > maximo ? throw new RegraVioladaException(frase, campo) : t;
    }

    /// <summary>Telefone com DDD: de 10 a 13 números (com ou sem o 55). Guarda como foi digitado.</summary>
    public static string? Telefone(string? telefone, string campo)
    {
        if (string.IsNullOrWhiteSpace(telefone))
        {
            return null;
        }

        var digitos = telefone.Count(char.IsAsciiDigit);
        return digitos is < 10 or > 13
            ? throw new RegraVioladaException("Telefone inválido: informe DDD e número.", campo)
            : telefone.Trim();
    }
}

/// <summary>O que a recepção informa na ficha, além do que fica na contraparte.</summary>
public sealed record FichaInformada(
    string? NomeSocial,
    DateOnly? DataDeNascimento,
    SexoDoPaciente Sexo,
    string? TelefoneSecundario,
    string? ResponsavelNome,
    string? ResponsavelParentesco,
    string? ResponsavelTelefone,
    string? ResponsavelCpf,
    string? ObservacaoAdministrativa);
