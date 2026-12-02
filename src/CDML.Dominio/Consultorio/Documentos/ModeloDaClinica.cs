using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Consultorio;

/// <summary>
/// Um modelo de documento DA CLÍNICA (v105, dono, 02/12/2026: "Vi que tem 'Meus modelos' mas não encontrei a parte de criar
/// modelos"): a gestão (Master e Gerente) cria e edita; vale para todos os profissionais, que o veem no documento depois dos
/// próprios. Texto puro, sem chave (dono, 27/11/2026): os dados do paciente saem sozinhos no cabeçalho da folha. Só tipos de
/// documento (<see cref="TiposDeModeloDeDocumento"/>); a frase e o modelo da evolução continuam do médico. Arquivar tira da lista.
/// </summary>
public sealed class ModeloDaClinica
{
    private ModeloDaClinica()
    {
        Nome = string.Empty;
        Texto = string.Empty;
        AlteradoPor = string.Empty;
    }

    public Guid Id { get; private set; }

    public TipoDeModeloDeTexto Tipo { get; private set; }

    public string Nome { get; private set; }

    public string Texto { get; private set; }

    public bool Ativo { get; private set; }

    public DateTimeOffset AlteradoEm { get; private set; }

    /// <summary>Quem criou ou mexeu por último (nome de quem fez login), para a lista mostrar.</summary>
    public string AlteradoPor { get; private set; }

    public static ModeloDaClinica Criar(TipoDeModeloDeTexto tipo, string? nome, string? texto, string autor, DateTimeOffset agora)
    {
        if (!Enum.IsDefined(tipo) || !TiposDeModeloDeDocumento.EhDeDocumento(tipo))
        {
            throw new RegraVioladaException("Escolha para que documento serve o modelo.", "tipo");
        }

        var m = new ModeloDaClinica { Id = Guid.NewGuid(), Tipo = tipo, Ativo = true };
        m.Alterar(nome, texto, autor, agora);
        return m;
    }

    public void Alterar(string? nome, string? texto, string autor, DateTimeOffset agora)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(autor);
        Texto = RegrasDoConsultorio.Texto(texto, ModeloDeTexto.TextoMaximo, "texto", "O texto")
            ?? throw new RegraVioladaException("Escreva o texto do modelo.", "texto");
        Nome = RegrasDoConsultorio.Texto(nome, ModeloDeTexto.NomeMaximo, "nome", "O nome")
            ?? throw new RegraVioladaException("Dê um nome ao modelo (por exemplo: Atestado de repouso).", "nome");
        AlteradoPor = autor.Trim().Length <= 200 ? autor.Trim() : autor.Trim()[..200];
        AlteradoEm = agora;
    }

    public void Arquivar(string autor, DateTimeOffset agora)
    {
        Ativo = false;
        AlteradoPor = autor;
        AlteradoEm = agora;
    }
}
