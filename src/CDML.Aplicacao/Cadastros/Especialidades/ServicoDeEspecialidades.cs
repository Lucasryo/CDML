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
        var profissionais = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Ativo).Select(p => new { p.Id, p.Nome, p.Especialidade }), ct)
            .ConfigureAwait(false);
        var ativos = profissionais.ToDictionary(p => p.Id, p => p.Nome);
        var ligacoes = (await Dados.ListarAsync(Dados.Ler<ProfissionalDaEspecialidade>(), ct).ConfigureAwait(false)).ToLookup(l => l.EspecialidadeId, l => l.ProfissionalId);
        var tipos = await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Ativo && t.Especialidade != null).Select(t => t.Especialidade!), ct)
            .ConfigureAwait(false);
        // v89: a contagem soma os ligados em "Quem atende" e os que têm a especialidade no cadastro, cada profissional uma vez.
        return lista.OrderByDescending(e => e.Ativa).ThenBy(e => e.Ordem).ThenBy(e => e.Nome, Ordem)
            .Select(e =>
            {
                var ligados = ligacoes[e.Id].Where(ativos.ContainsKey).ToList();
                // v90: o mesmo conjunto do Agendar (ProfissionalNaAgenda.QueAtende): o cadastro + a ligação, cada profissional uma vez.
                var quem = profissionais.Where(p => EspecialidadeDaClinica.MesmoNome(p.Especialidade, e.Nome)).Select(p => p.Id).Union(ligados).ToList();
                return new EspecialidadeNaTela(e.Id, e.Nome, e.TituloDoProfissional, e.Ordem, e.Ativa, quem.Count, tipos.Count(t => EspecialidadeDaClinica.MesmoNome(t, e.Nome)),
                    ligados, e.TextoALigar, e.LigacaoDispensada, quem, [.. quem.Select(id => ativos[id]).Order(Ordem)]);
            })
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
            if (dados.Profissionais is { } quem) await DefinirQuemAtendeAsync(e, quem, false, ct).ConfigureAwait(false);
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
            // A renomeação vem antes: o cadastro já tem o nome novo quando "Quem atende" confere quem foi desmarcado (v90).
            var levados = antes == e.Nome ? 0 : await RenomearNosRegistrosAsync(antes, e.Nome, ct).ConfigureAwait(false);
            if (dados.Profissionais is { } quem) await DefinirQuemAtendeAsync(e, quem, true, ct).ConfigureAwait(false);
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
                    $"Tipo de atendimento {t.Nome} ({t.DuracaoEmMinutos} min) cadastrado pelo catálogo inicial");
            }

            var resumo = new ResumoDoCatalogo(plano.EspecialidadesNovas.Select(e => e.Nome).ToList(), plano.EspecialidadesQueJaExistiam,
                plano.ExamesNovos.Select(x => x.Nome).ToList(), plano.ExamesQueJaExistiam);
            Auditar("catalogo.carregado", nameof(CatalogoInicialDaClinica), null,
                $"Catálogo inicial (versão {catalogo.Versao}) carregado: criados {resumo.Criados}, já existiam {resumo.JaExistiam}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return resumo;
        }, ct);

    public Task<Resultado> DispensarLigacaoAsync(Guid especialidadeId, bool dispensada, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasEspecialidades.Configurar, async () =>
        {
            var e = await ObterAsync(Dados.Consultar<EspecialidadeDaClinica>().Where(x => x.Id == especialidadeId), "Especialidade não encontrada: recarregue a tela.", null, ct)
                .ConfigureAwait(false);
            e.DispensarLigacao(dispensada, Autor, Agora);
            Auditar("especialidade.ligacao-dispensada", nameof(EspecialidadeDaClinica), e.Id,
                dispensada ? $"{e.Nome}: fica sem profissional ligado (dispensado)" : $"{e.Nome}: volta a pedir quem atende");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    /// <summary>v89: a escolha "Quem atende" vira a ligação exata (tira quem saiu, liga quem entrou); o texto antigo deixa de ser pendência.</summary>
    /// <param name="desmarcarNoCadastro">v90: no editar, a escolha veio marcada com quem tem a especialidade no cadastro; desmarcado, o
    /// cadastro deixa de tê-la. Na especialidade nova nada veio marcado, então o cadastro não muda.</param>
    private async Task DefinirQuemAtendeAsync(EspecialidadeDaClinica e, IReadOnlyList<Guid> quem, bool desmarcarNoCadastro, CancellationToken ct)
    {
        var escolhidos = quem.Distinct().ToList();
        var existem = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => escolhidos.Contains(p.Id)).Select(p => new { p.Id, p.Nome }), ct).ConfigureAwait(false);
        if (existem.Count != escolhidos.Count)
        {
            throw new RegraVioladaException("Um dos profissionais escolhidos não existe mais: recarregue a tela.", "profissionais");
        }

        var atuais = await Dados.ListarAsync(Dados.Consultar<ProfissionalDaEspecialidade>().Where(l => l.EspecialidadeId == e.Id), ct).ConfigureAwait(false);
        foreach (var l in atuais.Where(l => !escolhidos.Contains(l.ProfissionalId))) Dados.Remover(l);
        foreach (var p in escolhidos.Where(p => atuais.All(l => l.ProfissionalId != p))) Dados.Adicionar(ProfissionalDaEspecialidade.Ligar(e.Id, p, Autor, Agora));
        // v90: as duas pontas coerentes. Quem tem a especialidade no cadastro e foi desmarcado deixa de tê-la (senão continuaria
        // atendendo pelo cadastro, e "desmarcar" não desligaria).
        List<ProfissionalDaClinica> peloCadastro = desmarcarNoCadastro
            ? (await Dados.ListarAsync(Dados.Consultar<ProfissionalDaClinica>().Where(p => p.Ativo && p.Especialidade != null), ct).ConfigureAwait(false))
                .Where(p => EspecialidadeDaClinica.MesmoNome(p.Especialidade, e.Nome) && !escolhidos.Contains(p.Id)).ToList()
            : [];
        foreach (var p in peloCadastro)
        {
            p.TirarEspecialidade();
            Auditar("profissional.especialidade-tirada", nameof(ProfissionalDaClinica), p.Id, $"{p.Nome} desmarcado em Quem atende {e.Nome}: o cadastro deixa de ter a especialidade");
        }

        e.QuemAtendeEscolhido(Autor, Agora);
        Auditar("especialidade.quem-atende", nameof(EspecialidadeDaClinica), e.Id,
            $"Quem atende {e.Nome}: {(existem.Count == 0 ? "ninguém" : string.Join(", ", existem.Select(x => x.Nome).Order(Ordem)))}");
    }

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
        // v93: o preço da consulta (e do retorno) da especialidade é guardado pelo nome: vai junto, senão a linha perde o preço.
        var precos = await Dados.ListarAsync(Dados.Consultar<PrecoDoParticular>().Where(p => p.Especialidade != null), ct)
            .ConfigureAwait(false);
        profissionais = profissionais.Where(p => Era(p.Especialidade)).ToList();
        tipos = tipos.Where(p => Era(p.Especialidade)).ToList();
        esperas = esperas.Where(p => Era(p.Especialidade)).ToList();
        regras = regras.Where(p => Era(p.Especialidade)).ToList();
        retornos = retornos.Where(p => Era(p.Especialidade)).ToList();
        precos = precos.Where(p => Era(p.Especialidade)).ToList();
        profissionais.ForEach(p => p.RenomearEspecialidade(novo));
        tipos.ForEach(p => p.RenomearEspecialidade(novo));
        esperas.ForEach(p => p.RenomearEspecialidade(novo));
        regras.ForEach(p => p.RenomearEspecialidade(novo));
        retornos.ForEach(p => p.RenomearEspecialidade(novo));
        precos.ForEach(p => p.RenomearEspecialidade(novo));
        return profissionais.Count + tipos.Count + esperas.Count + regras.Count + retornos.Count + precos.Count;
    }
}
