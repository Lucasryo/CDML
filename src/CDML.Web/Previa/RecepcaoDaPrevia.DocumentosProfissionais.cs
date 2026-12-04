using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;

namespace CDML.Web.Previa;

/// <summary>
/// Os documentos profissionais na prévia (dono, 26/11/2026): o serviço de verdade (<see cref="DocumentosProfissionais"/>) sobre os
/// dados fictícios. Vendo como Profissional, a pessoa é a Dra. Lívia (emite por si, recebe o aviso e cancela); vendo como Master,
/// não é profissional nenhum (GestaoNaoAssina) e escolhe quem assina. A semente deixa um laudo emitido pelo Master em nome da
/// Dra. Lívia, para o sino dela ter o que mostrar.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    /// <summary>O Master da prévia, que não é ligado a profissional nenhum.</summary>
    public static readonly Guid IdDoMasterDaPrevia = Guid.Parse("00000000-0000-0000-0000-0000000000ad");

    public IDocumentosProfissionais DocumentosProfissionais(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        SemearDocumentosEmNome(dados, relogio.Agora);
        return new DocumentosProfissionais(dados, new QuemEmiteNaPrevia(usuario), relogio);
    }

    /// <summary>v111: o documento emitido em nome (pelo id de origem) foi cancelado na central fictícia.</summary>
    public bool CanceladoNaPrevia(IServiceProvider sp, Guid origemId)
    {
        var (dados, _, _) = Partes(sp);
        lock (_trava)
        {
            return dados.Ler<DocumentoNaCentralDeDocumentos>().Any(d => d.OrigemId == origemId && d.CanceladoEm != null);
        }
    }

    /// <summary>
    /// A emissão em nome na prévia (o consultório da prévia guarda a folha em memória): registra na central fictícia, com quem
    /// assina e quem emitiu, para a lista e o sino. Devolve o nome do assinante, ou nulo quando ele não pode assinar.
    /// </summary>
    public string? RegistrarEmNomeNaPrevia(IServiceProvider sp, TipoNaCentral tipo, Guid origemId, Guid pacienteId, string titulo, Guid assinanteId, string emitidoPor)
    {
        var (dados, _, relogio) = Partes(sp);
        lock (_trava)
        {
            var assinante = dados.Ler<ProfissionalDaClinica>().FirstOrDefault(p => p.Id == assinanteId && p.Ativo && p.Conselho != "");
            if (assinante is null) return null;
            var seq = dados.Ler<DocumentoNaCentralDeDocumentos>().Where(d => d.Ano == relogio.Agora.Year).Select(d => d.Sequencia).DefaultIfEmpty(0).Max() + 1;
            var registro = DocumentoNaCentralDeDocumentos.Registrar(tipo, origemId, null, pacienteId, relogio.Agora.Year, seq, DocumentoNaCentralDeDocumentos.NovoCodigo(),
                titulo, titulo, assinante.Nome, new Autor(IdDoMasterDaPrevia, emitidoPor), relogio.Agora);
            registro.Assinar(assinante.Id, new Autor(IdDoMasterDaPrevia, emitidoPor));
            dados.Por(registro);
            return assinante.Nome;
        }
    }

    /// <summary>
    /// A idade do paciente para a folha do documento sem atendimento (o núcleo a calcula do nascimento; a prévia lê a mesma ficha
    /// do documento): sem ela, a prévia mostrava a idade e a folha emitida não (Design, 26/11/2026).
    /// </summary>
    public async Task<int?> IdadeNaPreviaAsync(IServiceProvider sp, Guid pacienteId, CancellationToken ct = default)
    {
        var ficha = await DocumentosProfissionais(sp).FichaAsync(pacienteId, null, ct);
        var valor = ficha?.Campos.FirstOrDefault(c => c.Marcador == MarcadoresDoDocumento.Idade && !c.Falta)?.Valor;
        var numero = new string((valor ?? string.Empty).TakeWhile(char.IsDigit).ToArray());
        return int.TryParse(numero, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var i) ? i : null;
    }

    /// <summary>
    /// O conselho de quem assina, como a lista de assinantes formata ("CRM 100201/SP"), pelo nome; nulo sem cadastro. A folha
    /// emitida na prévia sai com o mesmo carimbo que a prévia do fluxo mostrou (Design, 26/11/2026).
    /// </summary>
    public string? ConselhoNaPrevia(IServiceProvider sp, string profissional)
    {
        var (dados, _, _) = Partes(sp);
        return dados.Ler<ProfissionalDaClinica>().Where(p => p.Nome == profissional && p.Conselho != "" && p.NumeroNoConselho != "")
            .Select(p => $"{p.Conselho} {p.NumeroNoConselho}/{p.UfDoConselho}").FirstOrDefault();
    }

    /// <summary>O nome de quem assina (ativo e com conselho), ou nulo.</summary>
    public string? AssinanteDaPrevia(IServiceProvider sp, Guid assinanteId)
    {
        var (dados, _, _) = Partes(sp);
        return dados.Ler<ProfissionalDaClinica>().FirstOrDefault(p => p.Id == assinanteId && p.Ativo && p.Conselho != "" && p.NumeroNoConselho != "")?.Nome;
    }

    /// <summary>A ficha fictícia para os marcadores do documento (a mesma leitura do motor).</summary>
    public Task<FichaNoDocumento?> FichaParaDocumentoAsync(IServiceProvider sp, Guid pacienteId, CancellationToken ct)
    {
        var (dados, _, relogio) = Partes(sp);
        return FichaDoDocumento.LerAsync(dados, pacienteId, null, relogio.Hoje, ct);
    }

    private bool _emNomeSemeado;

    private void SemearDocumentosEmNome(DadosEmMemoria d, DateTimeOffset agora)
    {
        lock (_trava)
        {
            if (_emNomeSemeado) return;
            _emNomeSemeado = true;
            var livia = d.Ler<ProfissionalDaClinica>().FirstOrDefault(p => p.Nome == "Dra. Lívia Moraes");
            var paciente = d.Ler<Contraparte>().FirstOrDefault(c => c.Tipo == TipoDeContraparte.Paciente && c.Nome == "Marta Coelho Dias");
            if (livia is null || paciente is null) return;
            var master = new Autor(IdDoMasterDaPrevia, "Master da prévia");
            var seq = d.Ler<DocumentoNaCentralDeDocumentos>().Where(x => x.Ano == agora.Year).Select(x => x.Sequencia).DefaultIfEmpty(0).Max() + 1;
            var laudo = DocumentoNaCentralDeDocumentos.Registrar(TipoNaCentral.Laudo, Guid.NewGuid(), null, paciente.Id, agora.Year, seq,
                DocumentoNaCentralDeDocumentos.NovoCodigo(), "Laudo médico", "Laudo médico\nPaciente: Marta Coelho Dias\n\nTexto fictício da prévia.",
                livia.Nome, master, agora.AddHours(-2));
            laudo.Assinar(livia.Id, master);
            d.Por(laudo);
        }
    }

    /// <summary>Vendo como Master (vê o consultório de todos), a pessoa não é a Dra. Lívia: o id do Master da prévia.</summary>
    private sealed class QuemEmiteNaPrevia(IUsuarioAtual usuario) : IUsuarioAtual
    {
        public Guid? Id => usuario.Pode(PermissoesDoConsultorio.VerTodos) ? IdDoMasterDaPrevia : usuario.Id;
        public string Nome => usuario.Nome;
        public bool Pode(string permissao) => usuario.Pode(permissao);
    }
}
