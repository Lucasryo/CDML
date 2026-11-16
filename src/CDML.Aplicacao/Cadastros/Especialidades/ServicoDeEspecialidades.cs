using System.Globalization;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Cadastros.Especialidades;

/// <summary>
/// O cadastro de especialidades da clínica e o catálogo inicial. Configurar é da gerência (<see cref="PermissoesDasEspecialidades.Configurar"/>,
/// decisão do dono, 16/11/2026); ler, quem vê a recepção, o faturamento ou configura. Cada ato grava inteiro, com
/// a trilha, num salvamento só.
/// </summary>
public sealed class ServicoDeEspecialidades(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDeEspecialidades
{
    private static readonly StringComparer Ordem = StringComparer.Create(CultureInfo.GetCultureInfo("pt-BR"), true);

    public async Task<IReadOnlyList<EspecialidadeNaTela>> ListarAsync(bool incluirInativas = false, CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDaRecepcao.Ver) && !Usuario.Pode(Faturamento.PermissoesDoFaturamento.Ver) && !Usuario.Pode(PermissoesDaRecepcao.VerPropriaAgenda)
            && !Usuario.Pode(PermissoesDasEspecialidades.Configurar))
        {
            throw new UnauthorizedAccessException(FraseSemPermissao(PermissoesDaRecepcao.Ver));
        }

        var lista = await Dados.ListarAsync(Dados.Ler<EspecialidadeDaClinica>().Where(e => incluirInativas || e.Ativa), ct).ConfigureAwait(false);
        var profissionais = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Ativo && p.Especialidade != null).Select(p => p.Especialidade!), ct)
            .ConfigureAwait(false);
        var tipos = await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Ativo && t.Especialidade != null).Select(t => t.Especialidade!), ct)
            .ConfigureAwait(false);
        return lista.OrderByDescending(e => e.Ativa).ThenBy(e => e.Ordem).ThenBy(e => e.Nome, Ordem)
            .Select(e => new EspecialidadeNaTela(e.Id, e.Nome, e.TituloDoProfissional, e.Ordem, e.Ativa,
                profissionais.Count(p => EspecialidadeDaClinica.MesmoNome(p, e.Nome)), tipos.Count(t => EspecialidadeDaClinica.MesmoNome(t, e.Nome))))
            .ToList();
    }

    public Task<Resultado<Guid>> CriarAsync(DadosDaEspecialidade dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasEspecialidades.Configurar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            await ConferirNomeUnicoAsync(dados.Nome, null, ct).ConfigureAwait(false);
            var ordem = dados.Ordem ?? await ProximaOrdemAsync(ct).ConfigureAwait(false);
            var e = EspecialidadeDaClinica.Criar(dados.Nome, dados.TituloDoProfissional, ordem, Autor, Agora);
            Dados.Adicionar(e);
            Auditar("especialidade.criada", nameof(EspecialidadeDaClinica), e.Id, $"Especialidade {e.Nome} cadastrada" + (e.TituloDoProfissional is { } t ? $" ({t})" : string.Empty));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return e.Id;
        }, ct);

    public Task<Resultado> AlterarAsync(Guid especialidadeId, DadosDaEspecialidade dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasEspecialidades.Configurar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var e = await ObterAsync(Dados.Consultar<EspecialidadeDaClinica>().Where(x => x.Id == especialidadeId), "Especialidade não encontrada: recarregue a tela.", null, ct)
                .ConfigureAwait(false);
            await ConferirNomeUnicoAsync(dados.Nome, especialidadeId, ct).ConfigureAwait(false);
            var antes = e.Nome;
            e.Alterar(dados.Nome, dados.TituloDoProfissional, dados.Ordem ?? e.Ordem, Autor, Agora);
            var levados = antes == e.Nome ? 0 : await RenomearNosRegistrosAsync(antes, e.Nome, ct).ConfigureAwait(false);
            Auditar("especialidade.alterada", nameof(EspecialidadeDaClinica), e.Id,
                antes == e.Nome ? $"Especialidade {e.Nome} alterada" : $"Especialidade renomeada de {antes} para {e.Nome}" + (levados > 0 ? $"; {levados} registro(s) passaram ao nome novo" : string.Empty));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> DefinirAtivaAsync(Guid especialidadeId, bool ativa, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasEspecialidades.Configurar, async () =>
        {
            var e = await ObterAsync(Dados.Consultar<EspecialidadeDaClinica>().Where(x => x.Id == especialidadeId), "Especialidade não encontrada: recarregue a tela.", null, ct)
                .ConfigureAwait(false);
            if (ativa)
            {
                e.Reativar(Autor, Agora);
            }
            else
            {
                e.Desativar(Autor, Agora);
            }

            Auditar(ativa ? "especialidade.reativada" : "especialidade.desativada", nameof(EspecialidadeDaClinica), e.Id, $"Especialidade {e.Nome} {(ativa ? "reativada" : "desativada")}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<ResumoDoCatalogo>> CarregarCatalogoInicialAsync(CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasEspecialidades.Configurar, async () =>
        {
            var catalogo = CatalogoInicialDaClinica.Padrao;
            var especialidades = await Dados.ListarAsync(Dados.Ler<EspecialidadeDaClinica>().Select(e => e.Nome), ct).ConfigureAwait(false);
            var tipos = await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Select(t => t.Nome), ct).ConfigureAwait(false);
            var plano = catalogo.Planejar(especialidades, tipos);
            var ordem = await ProximaOrdemAsync(ct).ConfigureAwait(false);
            foreach (var n in plano.EspecialidadesNovas)
            {
                var e = EspecialidadeDaClinica.Criar(n.Nome, n.Profissional, ordem, Autor, Agora);
                ordem += 10;
                Dados.Adicionar(e);
                Auditar("especialidade.criada", nameof(EspecialidadeDaClinica), e.Id, $"Especialidade {e.Nome} cadastrada pelo catálogo inicial");
            }

            foreach (var x in plano.ExamesNovos)
            {
                var t = CatalogoInicialDaClinica.TipoDe(x, Autor, Agora);
                Dados.Adicionar(t);
                Auditar("agenda.tipo-criado", nameof(TipoDeAtendimentoDaAgenda), t.Id,
                    $"Tipo de atendimento {t.Nome} ({(t.EmParceria ? "em parceria" : $"na clínica, {t.DuracaoEmMinutos} min")}) cadastrado pelo catálogo inicial");
            }

            var resumo = new ResumoDoCatalogo(plano.EspecialidadesNovas.Select(e => e.Nome).ToList(), plano.EspecialidadesQueJaExistiam,
                plano.ExamesNovos.Select(x => x.Nome).ToList(), plano.ExamesQueJaExistiam);
            Auditar("catalogo.carregado", nameof(CatalogoInicialDaClinica), null,
                $"Catálogo inicial (versão {catalogo.Versao}) carregado: criados {resumo.Criados}, já existiam {resumo.JaExistiam}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return resumo;
        }, ct);

    private async Task<int> ProximaOrdemAsync(CancellationToken ct)
    {
        var ordens = await Dados.ListarAsync(Dados.Ler<EspecialidadeDaClinica>().Select(e => e.Ordem), ct).ConfigureAwait(false);
        return ordens.Count == 0 ? 10 : Math.Min(ordens.Max() + 10, EspecialidadeDaClinica.OrdemMaxima);
    }

    private async Task ConferirNomeUnicoAsync(string? nome, Guid? exceto, CancellationToken ct)
    {
        var n = EspecialidadeDaClinica.Limpar(nome);
        if (n is null)
        {
            return;
        }

        var outras = await Dados.ListarAsync(Dados.Ler<EspecialidadeDaClinica>().Where(e => e.Id != exceto).Select(e => new { e.Nome, e.Ativa }), ct).ConfigureAwait(false);
        var igual = outras.FirstOrDefault(o => EspecialidadeDaClinica.MesmoNome(o.Nome, n));
        if (igual is not null)
        {
            throw new RegraVioladaException(igual.Ativa ? $"{igual.Nome} já está no cadastro." : $"{igual.Nome} já está no cadastro, desativada: reative-a em vez de criar outra.", "nome");
        }
    }

    /// <summary>Leva o nome novo, no mesmo salvamento, a tudo que guardava o antigo. Devolve quantos registros mudaram.</summary>
    private async Task<int> RenomearNosRegistrosAsync(string antigo, string novo, CancellationToken ct)
    {
        // O texto antigo pode estar com outra caixa (gravado antes do cadastro): a comparação é a do cadastro, em memória.
        bool Era(string? e) => EspecialidadeDaClinica.MesmoNome(e, antigo);
        var profissionais = await Dados.ListarAsync(Dados.Consultar<ProfissionalDaClinica>().Where(p => p.Especialidade != null), ct)
            .ConfigureAwait(false);
        var tipos = await Dados.ListarAsync(Dados.Consultar<TipoDeAtendimentoDaAgenda>().Where(p => p.Especialidade != null), ct)
            .ConfigureAwait(false);
        var esperas = await Dados.ListarAsync(Dados.Consultar<PedidoDeEspera>().Where(p => p.Especialidade != null), ct)
            .ConfigureAwait(false);
        var regras = await Dados.ListarAsync(Dados.Consultar<RegraDeRetencao>().Where(p => p.Especialidade != null), ct)
            .ConfigureAwait(false);
        var retornos = await Dados.ListarAsync(Dados.Consultar<RetornoDevido>().Where(p => p.Especialidade != null), ct)
            .ConfigureAwait(false);
        profissionais = profissionais.Where(p => Era(p.Especialidade)).ToList();
        tipos = tipos.Where(p => Era(p.Especialidade)).ToList();
        esperas = esperas.Where(p => Era(p.Especialidade)).ToList();
        regras = regras.Where(p => Era(p.Especialidade)).ToList();
        retornos = retornos.Where(p => Era(p.Especialidade)).ToList();
        profissionais.ForEach(p => p.RenomearEspecialidade(novo));
        tipos.ForEach(p => p.RenomearEspecialidade(novo));
        esperas.ForEach(p => p.RenomearEspecialidade(novo));
        regras.ForEach(p => p.RenomearEspecialidade(novo));
        retornos.ForEach(p => p.RenomearEspecialidade(novo));
        return profissionais.Count + tipos.Count + esperas.Count + regras.Count + retornos.Count;
    }
}
