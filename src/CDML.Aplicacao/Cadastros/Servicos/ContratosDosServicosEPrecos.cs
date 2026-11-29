using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;

namespace CDML.Aplicacao.Cadastros.Servicos;

// v93 (dono, 29/11/2026): "Serviços e preços" num lugar só. O catálogo de tudo o que a clínica vende (consultas, exames,
// procedimentos e sessões, pacotes) com os preços ao lado: Particular e uma coluna por convênio ativo. Sem profissional
// obrigatório. Contratos em Shared/CDML/precos-cliente/CONTRATOS-v93.md.
// v95 (dono, 29/11/2026: "quero PROFISSIONAL e o tipo de atendimento é o que selecionar, sem isso de especialidade"; "retira isso de
// retorno grátis"): toda linha é um tipo de atendimento de nome livre (ou um pacote); nada de especialidade nem de retorno grátis na
// tela. Contratos em Shared/CDML/precos-cliente/CONTRATOS-v95.md.

/// <summary>O que é a linha: um tipo de atendimento pela natureza dele (consulta, retorno, exame, procedimento ou sessão), o pacote ou a geral.</summary>
public enum TipoDeServico
{
    Consulta = 1,
    Exame = 3,
    Sessao = 4,
    Pacote = 5,

    /// <summary>
    /// O preço que vale para todo o tipo, sem tipo de atendimento ("Consulta (qualquer)", "Retorno (qualquer)", "Exame (qualquer)",
    /// "Procedimento ou sessão (qualquer)"): a tabela antiga deixava gravar, e a recepção continua cobrando por ele.
    /// O Id é fixo por tipo (<see cref="ChaveDoServico.Geral"/>). Não se cria nem se desativa: só o preço muda.
    /// </summary>
    Geral = 6,

    /// <summary>v95: o retorno é um tipo de atendimento comum, com o próprio preço (pode ser R$ 0,00).</summary>
    Retorno = 7,
}

/// <summary>As pílulas da tela.</summary>
public enum GrupoDeServicos
{
    Todos = 0,
    Consultas = 1,
    Exames = 2,
    Sessoes = 3,
    Pacotes = 4,
}

/// <summary>Identifica a linha: Consulta, Retorno, Exame e Sessao → TipoDeAtendimentoId; Pacote → PacoteDoCatalogo.Id; Geral → o tipo (fixo).</summary>
public sealed record ChaveDoServico(TipoDeServico Tipo, Guid Id)
{
    /// <summary>O texto estável da chave, para a URL e os robôs ("exame:{id}").</summary>
    public override string ToString() => $"{Tipo.ToString().ToLowerInvariant()}:{Id}";

    /// <summary>A chave da linha geral do tipo (o Id leva o número do tipo de atendimento).</summary>
    public static ChaveDoServico Geral(CDML.Dominio.Recepcao.TipoDeAgendamento tipo) => new(TipoDeServico.Geral, new Guid((int)tipo, 0, 0, new byte[8]));

    /// <summary>O tipo de atendimento da linha geral (nulo se a chave não é geral).</summary>
    public CDML.Dominio.Recepcao.TipoDeAgendamento? TipoDoGeral =>
        Tipo == TipoDeServico.Geral && Enum.IsDefined((CDML.Dominio.Recepcao.TipoDeAgendamento)Id.ToByteArray()[0]) ? (CDML.Dominio.Recepcao.TipoDeAgendamento)Id.ToByteArray()[0] : null;

    public static ChaveDoServico? Ler(string? texto)
    {
        var partes = (texto ?? string.Empty).Split(':', 2);
        // O link antigo da v93 ("tipodeconsulta:{id}") abre a mesma linha, que agora é Consulta.
        if (partes.Length == 2 && string.Equals(partes[0], "tipodeconsulta", StringComparison.OrdinalIgnoreCase)) partes[0] = nameof(TipoDeServico.Consulta);
        return partes.Length == 2 && Enum.TryParse<TipoDeServico>(partes[0], ignoreCase: true, out var tipo) && Enum.IsDefined(tipo) && Guid.TryParse(partes[1], out var id)
            ? new ChaveDoServico(tipo, id) : null;
    }
}

/// <summary>Uma coluna de preço: a primeira é o Particular (ConvenioId nulo); depois, um convênio ativo por coluna, pelo nome.</summary>
public sealed record ColunaDePreco(Guid? ConvenioId, string Nome, bool EhOperadoraAns);

/// <summary>Uma célula: o preço vigente hoje (nulo = "—"). Exceções = quantos preços só de um profissional há nesta coluna.
/// PrecoId (v95.1): o preço vigente, para o "Remover preço" (nulo no pacote e na célula vazia).</summary>
public sealed record PrecoNaCelula(Guid? ConvenioId, decimal? Valor, DateOnly? Desde, int Excecoes = 0, bool Editavel = true, Guid? PrecoId = null);

/// <param name="Usado">v95.1: já foi usado (agendamento, pacote vendido, atendimento, guia, preço cobrado…): o menu da linha mostra
/// "Remover" (desativa); nunca usado, "Excluir" (apaga).</param>
public sealed record ServicoNaLista(ChaveDoServico Chave, string Nome, int? DuracaoEmMinutos,
    IReadOnlyList<PrecoNaCelula> Precos, bool Ativo, int? Sessoes = null, int? ValidadeEmDias = null, bool Usado = false)
{
    public GrupoDeServicos Grupo => GrupoDe(Chave);

    public static GrupoDeServicos GrupoDe(TipoDeServico tipo) => tipo switch
    {
        TipoDeServico.Consulta or TipoDeServico.Retorno => GrupoDeServicos.Consultas,
        TipoDeServico.Exame => GrupoDeServicos.Exames,
        TipoDeServico.Sessao => GrupoDeServicos.Sessoes,
        _ => GrupoDeServicos.Pacotes,
    };

    /// <summary>O grupo da linha (a geral vai ao grupo do tipo dela).</summary>
    public static GrupoDeServicos GrupoDe(ChaveDoServico chave) => chave.TipoDoGeral switch
    {
        CDML.Dominio.Recepcao.TipoDeAgendamento.Consulta or CDML.Dominio.Recepcao.TipoDeAgendamento.Retorno => GrupoDeServicos.Consultas,
        CDML.Dominio.Recepcao.TipoDeAgendamento.Exame => GrupoDeServicos.Exames,
        CDML.Dominio.Recepcao.TipoDeAgendamento.Sessao => GrupoDeServicos.Sessoes,
        _ => GrupoDe(chave.Tipo),
    };

    /// <summary>A célula de uma coluna (ConvenioId nulo = Particular).</summary>
    public PrecoNaCelula? Celula(Guid? convenioId) => Precos.FirstOrDefault(p => p.ConvenioId == convenioId);
}

/// <param name="Busca">Sem acento nem caixa, no nome e no tipo ("consulta cardiológica", "usg", "diu", "retorno").</param>
/// <param name="SoInativos">v95.1: o filtro "Desativados" (só os removidos, para reativar).</param>
public sealed record FiltroDoCatalogo(string? Busca = null, GrupoDeServicos Grupo = GrupoDeServicos.Todos, bool Inativos = false,
    int Pagina = 1, int TamanhoDaPagina = 50, bool SoInativos = false);

/// <summary>A lista paginada com as contagens das pílulas (sobre a busca, sem o filtro de grupo).</summary>
public sealed record CatalogoDeServicosNaTela(IReadOnlyList<ColunaDePreco> Colunas, IReadOnlyList<ServicoNaLista> Linhas, int Total,
    IReadOnlyDictionary<GrupoDeServicos, int> Contagens, int Pagina, int TamanhoDaPagina)
{
    public int Paginas => Math.Max(1, (int)Math.Ceiling(Total / (double)Math.Max(1, TamanhoDaPagina)));
}

/// <summary>Um preço do histórico (o vigente tem Ate nulo; o corrigido no mesmo dia tem Ate antes de De).</summary>
public sealed record PrecoNoHistorico(Guid PrecoId, Guid? ConvenioId, string Coluna, string? Profissional, decimal Valor, DateOnly De, DateOnly? Ate,
    string CriadoPor, DateTimeOffset CriadoEm)
{
    public bool Vigente(DateOnly hoje) => De <= hoje && (Ate is null || Ate >= hoje);

    public bool Corrigido => Ate is { } a && a < De;
}

/// <summary>Uma exceção: o preço só de um profissional, vigente hoje.</summary>
public sealed record ExcecaoDeProfissional(Guid PrecoId, Guid ProfissionalId, string Profissional, Guid? ConvenioId, string Coluna, decimal Valor, DateOnly Desde);

/// <summary>O serviço aberto no pop-out grande.</summary>
public sealed record ServicoNaTela(ChaveDoServico Chave, string Nome, int? DuracaoEmMinutos, bool Ativo,
    IReadOnlyList<ColunaDePreco> Colunas, IReadOnlyList<PrecoNaCelula> Precos,
    IReadOnlyList<ExcecaoDeProfissional> Excecoes, IReadOnlyList<PrecoNoHistorico> Historico,
    IReadOnlyList<OpcaoDeLista> Profissionais,
    string? CodigoDoProcedimento = null, string? InstrucoesDePreparo = null, ExameNoMapaDoCorpo? Mapa = null,
    int? Sessoes = null, int? ValidadeEmDias = null, ChaveDoServico? SessaoDoPacote = null, string? NomeDaSessaoDoPacote = null);

/// <summary>Um preço inicial do "Novo serviço" (ConvenioId nulo = Particular). Valor nulo: a coluna fica sem preço.</summary>
public sealed record PrecoInicial(Guid? ConvenioId, decimal? Valor);

/// <summary>
/// "Novo serviço" (v95): o nome é livre em todos os tipos ("Consulta cardiológica", "Colocação de DIU", "Retorno"). Tipo: Consulta,
/// Retorno, Exame, Sessao ou Pacote. Pacote: Sessoes, ValidadeEmDias (padrão 90) e SessaoDoPacote (a sessão que ele consome; nula cria
/// uma sessão com o nome do pacote); o preço é o Particular de Precos.
/// </summary>
public sealed record NovoServico(TipoDeServico Tipo, string? Nome, int? DuracaoEmMinutos, IReadOnlyList<PrecoInicial> Precos,
    int? Sessoes = null, int? ValidadeEmDias = 90, ChaveDoServico? SessaoDoPacote = null);

/// <summary>O que o pop-out muda além dos preços. Nulo: o que estava fica. Texto vazio ("") limpa código e preparo.</summary>
public sealed record DadosDoServico(string? Nome = null, int? DuracaoEmMinutos = null,
    string? CodigoDoProcedimento = null, string? InstrucoesDePreparo = null, ExameNoMapaDoCorpo? Mapa = null,
    int? Sessoes = null, int? ValidadeEmDias = null);

/// <summary>
/// Pôr, trocar ou tirar um preço (a edição na célula e no pop-out). Valor nulo: o vigente deixa de valer (a célula volta a "—").
/// Desde nulo: hoje. Preço igual ao vigente: nada muda. ProfissionalId: a exceção (só muda o preço, dentro do tipo).
/// No pacote, só a coluna Particular: o pacote sai do catálogo e entra outro igual com o preço novo (quem já comprou não muda).
/// </summary>
public sealed record DefinicaoDePreco(ChaveDoServico Servico, Guid? ConvenioId, decimal? Valor, DateOnly? Desde = null, Guid? ProfissionalId = null);

/// <summary>v93: a tela Configuração › Serviços e preços. Ler pede a permissão da tabela do particular ou a do cadastro dos serviços.</summary>
public interface IServicosEPrecos
{
    Task<CatalogoDeServicosNaTela> ListarAsync(FiltroDoCatalogo filtro, CancellationToken ct = default);

    /// <summary>Nulo: não existe (a tela diz "recarregue").</summary>
    Task<ServicoNaTela?> AbrirAsync(ChaveDoServico chave, CancellationToken ct = default);

    /// <summary>Tudo num salvamento só (tipo, preços, pacote) com a trilha; ou nada.</summary>
    Task<Resultado<ChaveDoServico>> CriarAsync(NovoServico novo, CancellationToken ct = default);

    Task<Resultado> AlterarAsync(ChaveDoServico chave, DadosDoServico dados, CancellationToken ct = default);

    /// <summary>Vigência nova; o vigente da mesma chave fecha na véspera e vai ao histórico.</summary>
    Task<Resultado> DefinirPrecoAsync(DefinicaoDePreco preco, CancellationToken ct = default);

    /// <summary>Desativa (tipo) ou tira do catálogo (pacote). Nada se apaga.</summary>
    Task<Resultado> DesativarAsync(ChaveDoServico chave, CancellationToken ct = default);

    Task<Resultado> ReativarAsync(ChaveDoServico chave, CancellationToken ct = default);

    /// <summary>v95.1: quanto o serviço já foi usado (nulo: não existe). Nunca usado: Excluir; usado: Remover (= <see cref="DesativarAsync"/>).</summary>
    Task<UsoDoServico?> UsoAsync(ChaveDoServico chave, CancellationToken ct = default);

    /// <summary>v95.1: apaga de verdade o serviço NUNCA usado, com os preços dele, e deixa a trilha. Usado: recusa ("use Remover").</summary>
    Task<Resultado> ExcluirAsync(ChaveDoServico chave, CancellationToken ct = default);

    /// <summary>
    /// v95.1 "Remover preço" (particular, convênio ou exceção do profissional). Nunca cobrado: o preço é excluído (Valor = true). Já
    /// cobrado: para de valer ontem e fica no histórico (Valor = false; o que começou hoje é corrigido no mesmo dia).
    /// </summary>
    Task<Resultado<bool>> RemoverPrecoAsync(Guid precoId, CancellationToken ct = default);
}

/// <summary>v95.1: o uso do serviço. Agendamentos: quantos o usam (a frase do "Remover"); Outros: pacote vendido, atendimento, guia,
/// pedido, regra ou preço já cobrado.</summary>
public sealed record UsoDoServico(int Agendamentos, int Outros)
{
    public bool Usado => Agendamentos + Outros > 0;
}
