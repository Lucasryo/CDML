using System.Text.RegularExpressions;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;

namespace CDML.Aplicacao.Consultorio;

/// <summary>
/// v118 (pedido da clínica): a aba "Documentos emitidos" lê a central de documentos (todo tipo, um registro por papel), com o
/// conteúdo congelado na emissão. A regra de quem vê mora aqui, num lugar só (<see cref="VisiveisAsync"/>).
/// </summary>
public sealed class ConsultasDosEmitidos(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : BaseDoConsultorio(dados, usuario, relogio), IConsultasDosEmitidos
{
    public const int PeriodoMaximoEmDias = 92;

    public async Task<EmitidosNaTela> EmitidosAsync(FiltroDeEmitidos filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if (filtro.Ate < filtro.De || filtro.Ate.DayNumber - filtro.De.DayNumber > PeriodoMaximoEmDias)
        {
            throw new Dominio.Financeiro.RegraVioladaException($"Escolha um período de até {PeriodoMaximoEmDias} dias.", "periodo");
        }

        var tamanho = Math.Clamp(filtro.TamanhoDaPagina, 1, 100);
        var numero = Math.Max(1, filtro.Pagina);
        var (q, veTodos) = await VisiveisAsync(ct).ConfigureAwait(false);
        if (q is null)
        {
            return new EmitidosNaTela(new Pagina<LinhaDeEmitido>([], 0, 1, tamanho), false, []);
        }

        var de = new DateTimeOffset(filtro.De.ToDateTime(TimeOnly.MinValue), Agora.Offset);
        var ate = new DateTimeOffset(filtro.Ate.AddDays(1).ToDateTime(TimeOnly.MinValue), Agora.Offset);
        q = q.Where(d => d.EmitidoEm >= de && d.EmitidoEm < ate);
        if (filtro.Tipo is { } tipo)
        {
            q = q.Where(d => d.Tipo == tipo);
        }

        if (veTodos && filtro.ProfissionalId is { } profissional)
        {
            q = q.Where(d => d.AssinanteId == profissional);
        }

        var linhas = from d in q
                     join c in Dados.Ler<Contraparte>() on d.PacienteId equals c.Id
                     select new { D = d, c.Nome };
        if (!string.IsNullOrWhiteSpace(filtro.Paciente))
        {
            // O nome acha com ou sem acento ("Joao" acha "João"): ~* no PostgreSQL, como a busca de pacientes (BuscaSemAcento). Cada
            // palavra vale por si ("livia prado" acha "Lívia Exemplo Prado").
            foreach (var palavra in filtro.Paciente.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(5))
            {
                var padrao = BuscaSemAcento.Padrao(palavra);
                linhas = linhas.Where(x => Regex.IsMatch(x.Nome, padrao, RegexOptions.IgnoreCase));
            }
        }

        var total = await Dados.ContarAsync(linhas, ct).ConfigureAwait(false);
        var pagina = await Dados.ListarAsync(linhas.OrderByDescending(x => x.D.EmitidoEm).ThenBy(x => x.D.Id).Skip((numero - 1) * tamanho).Take(tamanho), ct)
            .ConfigureAwait(false);
        var controlada = await LeProntuarioInternoAsync(ct).ConfigureAwait(false);
        var autor = await AutorDoRegistroClinico.ResolverAsync(Dados, ct).ConfigureAwait(false);
        var eu = (await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false))?.Id;
        var itens = pagina.Select(x => new LinhaDeEmitido(x.D.Id, x.D.Tipo, x.D.Titulo, x.D.Numero, x.D.OrigemId, x.D.PacienteId, x.Nome,
            autor(x.D.ProfissionalNome) ?? x.D.ProfissionalNome, x.D.EmitidoEmNome ? x.D.EmitidoPorNome : null, x.D.EmitidoEm, x.D.Situacao, Imprime(x.D, controlada),
            PodeCorrigir(x.D, eu), x.D.AtendimentoId)).ToList();
        var profissionais = veTodos
            ? (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Ativo).OrderBy(p => p.Nome).Select(p => new { p.Id, p.Nome }), ct).ConfigureAwait(false))
                .Select(p => new OpcaoDeLista(p.Id, p.Nome)).ToList()
            : [];
        return new EmitidosNaTela(new Pagina<LinhaDeEmitido>(itens, total, numero, tamanho), veTodos, profissionais);
    }

    public async Task<FolhaDoEmitido?> FolhaAsync(Guid id, CancellationToken ct = default)
    {
        var (q, _) = await VisiveisAsync(ct).ConfigureAwait(false);
        var d = q is null ? null : await Dados.PrimeiroAsync(q.Where(x => x.Id == id), ct).ConfigureAwait(false);
        if (d is null)
        {
            return null;
        }

        RegistrarLeitura(d.PacienteId, OndeFoiLido.Documento, d.Id, $"{d.Titulo} nº {d.Numero} (aberto em Documentos emitidos)");
        await Dados.SalvarAsync(ct).ConfigureAwait(false);

        var (paciente, _) = await PacienteAsync(d.PacienteId, ct).ConfigureAwait(false);
        var prof = d.AssinanteId is { } assinante
            ? await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == assinante), ct).ConfigureAwait(false)
            : null;
        var autor = await AutorDoRegistroClinico.ResolverAsync(Dados, ct).ConfigureAwait(false);
        var data = DateOnly.FromDateTime(d.EmitidoEm.ToOffset(Agora.Offset).DateTime);
        return new FolhaDoEmitido(d.Id, d.Tipo, d.Titulo, d.Numero, d.Codigo, paciente, CentralDeDocumentos.Corpo(d.Conteudo),
            prof?.Nome ?? autor(d.ProfissionalNome) ?? d.ProfissionalNome, d.AssinanteId,
            prof is null ? null : $"{prof.Conselho} {prof.NumeroNoConselho}/{prof.UfDoConselho}", prof?.Especialidade, data, d.Situacao,
            Imprime(d, await LeProntuarioInternoAsync(ct).ConfigureAwait(false)),
            await FichaDoDocumento.CabecalhoAsync(Dados, d.PacienteId, Hoje, ct).ConfigureAwait(false));
    }

    public async Task<bool> RegistrarImpressaoAsync(Guid id, CancellationToken ct = default)
    {
        var (q, _) = await VisiveisAsync(ct).ConfigureAwait(false);
        var d = q is null ? null : await Dados.PrimeiroAsync(q.Where(x => x.Id == id), ct).ConfigureAwait(false);
        if (d is null || !Imprime(d, await LeProntuarioInternoAsync(ct).ConfigureAwait(false)))
        {
            return false;
        }

        RegistrarLeitura(d.PacienteId, OndeFoiLido.Documento, d.Id, $"{d.Titulo} nº {d.Numero} impresso em Documentos emitidos");
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return true;
    }

    /// <summary>Cancelado não se imprime; a receita de controle especial, só por quem lê o prontuário (Portaria 344: 2ª via é do médico).</summary>
    private static bool Imprime(DocumentoNaCentralDeDocumentos d, bool leProntuario) =>
        d.CanceladoEm is null && (d.Tipo != TipoNaCentral.ReceitaDeControleEspecial || leProntuario);

    /// <summary>
    /// Quem vê o quê: o consultório de todos (Master) e "ver e imprimir documentos emitidos" (Gerente, Recepção) veem todos; o
    /// profissional ligado vê os que ele assina e os que ele mesmo emitiu (e os de antes da assinatura, pelo nome); o resto, nada.
    /// </summary>
    private async Task<(IQueryable<DocumentoNaCentralDeDocumentos>? Consulta, bool VeTodos)> VisiveisAsync(CancellationToken ct)
    {
        var q = Dados.Ler<DocumentoNaCentralDeDocumentos>();
        if (Usuario.Pode(PermissoesDoConsultorio.VerTodos) || Usuario.Pode(PermissoesDoConsultorio.VerEImprimirDocumentos))
        {
            return (q, true);
        }

        if (!Usuario.Pode(PermissoesDoConsultorio.Atender) || await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false) is not { } eu)
        {
            return (null, false);
        }

        var usuarioId = Usuario.Id;
        return (q.Where(d => d.AssinanteId == eu.Id || (usuarioId != null && d.EmitidoPorId == usuarioId) || (d.AssinanteId == null && d.ProfissionalNome == eu.Nome)), false);
    }
}
