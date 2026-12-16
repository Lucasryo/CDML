using System.Linq.Expressions;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Acesso;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Cadastros.Profissionais;

/// <param name="recursos">O recurso "juntar-profissionais": desligado, o juntar recusa (a procura por parecidos ao cadastrar continua).</param>
public sealed partial class ServicoDeProfissionaisDuplicados(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ITransacaoDoBanco transacao,
    CDML.Aplicacao.Recursos.IServicoDeRecursos? recursos = null)
    : ServicoDoFinanceiro(dados, usuario, relogio), IProfissionaisDuplicados
{
    private const string FraseSoMaster = "Juntar profissionais é de quem administra os acessos (o Master).";

    public async Task<IReadOnlyList<ProfissionalParecido>> ParecidosAsync(string? nome, string? conselho, string? numero, string? uf, Guid? exceto = null,
        CancellationToken ct = default)
    {
        ExigirVerACadastro();
        if (ProfissionaisParecidos.PalavrasDoNome(nome).Count < 2 && ProfissionaisParecidos.DigitosDoRegistro(numero).Length < 4)
        {
            return [];
        }

        var todos = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.JuntadoEmId == null && p.Id != exceto), ct).ConfigureAwait(false);
        var achados = todos.Select(p => (P: p, Grau: ProfissionaisParecidos.Comparar(nome, conselho, numero, uf, p)))
            .Where(x => x.Grau != SemelhancaDeProfissional.Nenhuma).ToList();
        if (achados.Count == 0)
        {
            return [];
        }

        var ids = achados.Select(x => x.P.Id).ToList();
        var contagem = (await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => ids.Contains(a.ProfissionalId)).GroupBy(a => a.ProfissionalId)
            .Select(g => new { Id = g.Key, N = g.Count() }), ct).ConfigureAwait(false)).ToDictionary(x => x.Id, x => x.N);
        var comAcesso = (await Dados.ListarAsync(Dados.Ler<AgendaDoProfissional>().Where(a => ids.Contains(a.Id) && a.UsuarioId != null).Select(a => a.Id), ct)
            .ConfigureAwait(false)).ToHashSet();
        return achados.OrderByDescending(x => x.Grau).ThenByDescending(x => contagem.GetValueOrDefault(x.P.Id)).ThenBy(x => x.P.Nome, StringComparer.Ordinal)
            .Select(x => new ProfissionalParecido(x.P.Id, x.P.Nome, Registro(x.P), x.P.Ativo, contagem.GetValueOrDefault(x.P.Id), comAcesso.Contains(x.P.Id),
                x.Grau == SemelhancaDeProfissional.MesmoRegistro)).ToList();
    }

    public async Task<IReadOnlyList<ParDeDuplicados>> PossiveisDuplicadosAsync(CancellationToken ct = default)
    {
        ExigirVerACadastro();
        var todos = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.JuntadoEmId == null), ct).ConfigureAwait(false);
        var pares = new List<ParDeDuplicados>();
        foreach (var a in todos.Where(p => p.Ativo))
        {
            // O parecido com mais peso primeiro: o ativo antes do desativado, o mais antigo antes do novo.
            var outro = todos.Where(b => b.Id != a.Id && !a.EDiferenteDe(b.Id) && !b.EDiferenteDe(a.Id)
                    && ProfissionaisParecidos.Comparar(a.Nome, a.Conselho, a.NumeroNoConselho, a.UfDoConselho, b) != SemelhancaDeProfissional.Nenhuma)
                .OrderByDescending(b => b.Ativo).ThenBy(b => b.CriadoEm).FirstOrDefault();
            if (outro is not null)
            {
                pares.Add(new ParDeDuplicados(a.Id, outro.Id, outro.Nome));
            }
        }

        return pares;
    }

    public async Task<Resultado<PrevisaoDaJuncao>> PreverAsync(Guid ficaId, Guid saiId, CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDoAcesso.Gerenciar))
        {
            return Resultado.Falha<PrevisaoDaJuncao>(FraseSoMaster, null, MotivoDaFalha.SemPermissao);
        }

        return await ExecutarAsync(PermissoesDoAcesso.Gerenciar, async () =>
        {
            var (fica, sai) = await CadastrosAsync(ficaId, saiId, paraAlterar: false, ct).ConfigureAwait(false);
            var passam = new List<(string, int)>();
            foreach (var p in Passagens)
            {
                if (await p.Contar(Dados, saiId, ct).ConfigureAwait(false) is > 0 and var n)
                {
                    passam.Add((p.OQue, n));
                }
            }

            var avisos = new List<string>();
            foreach (var p in PassamSeOQueFicaNaoTem)
            {
                var doQueSai = await p.Contar(Dados, saiId, ct).ConfigureAwait(false);
                if (doQueSai == 0)
                {
                    continue;
                }

                if (await p.Contar(Dados, ficaId, ct).ConfigureAwait(false) > 0)
                {
                    avisos.Add($"{fica.Nome} já tem {p.OQue}: valem os dele; os de {sai.Nome} ficam no cadastro desativado.");
                }
                else
                {
                    passam.Add((p.OQue, doQueSai));
                }
            }

            if (await Dados.ContarAsync(Dados.Ler<CidFavorito>().Where(c => c.ProfissionalId == saiId), ct).ConfigureAwait(false) is > 0 and var cids)
            {
                passam.Add(("CIDs favoritos", cids));
            }

            var agendas = await Dados.ListarAsync(Dados.Ler<AgendaDoProfissional>().Where(a => a.Id == ficaId || a.Id == saiId), ct).ConfigureAwait(false);
            var usuarioDoQueFica = agendas.FirstOrDefault(a => a.Id == ficaId)?.UsuarioId;
            var usuarioDoQueSai = agendas.FirstOrDefault(a => a.Id == saiId)?.UsuarioId;
            if (usuarioDoQueSai is { } us)
            {
                var login = await Dados.PrimeiroAsync(Dados.Ler<Usuario>().Where(u => u.Id == us).Select(u => u.Email), ct).ConfigureAwait(false);
                if (usuarioDoQueFica is null)
                {
                    passam.Add(($"acesso ao sistema ({login})", 1));
                }
                else
                {
                    avisos.Add($"Os dois têm acesso. O de {fica.Nome} continua; o login {login} deixa de ser de profissional: desative-o em Acessos se não for mais usado.");
                }
            }

            if (fica.AssinaturaArquivo is null && sai.AssinaturaArquivo is not null)
            {
                passam.Add(("assinatura digitalizada", 1));
            }

            if (fica.Incompleto && !sai.Incompleto)
            {
                avisos.Add($"{fica.Nome} veio de outro sistema sem o registro completo: fica com {Registro(sai)}.");
            }

            if (!fica.Ativo)
            {
                avisos.Add($"{fica.Nome} está desativado: volta a ficar ativo.");
            }

            // Registros diferentes não impedem (um deles pode estar digitado errado, e corrigir para o mesmo número o motor recusa):
            // o Master confere e decide, com o motivo na trilha.
            if (!fica.Incompleto && !sai.Incompleto && ProfissionaisParecidos.Comparar(null, fica.Conselho, fica.NumeroNoConselho, fica.UfDoConselho, sai) != SemelhancaDeProfissional.MesmoRegistro)
            {
                avisos.Add($"Os registros são diferentes ({Registro(fica)} e {Registro(sai)}): confira se é mesmo a mesma pessoa. Fica valendo o de {fica.Nome}.");
            }

            return new PrevisaoDaJuncao(fica.Id, fica.Nome, Registro(fica), sai.Id, sai.Nome, Registro(sai), passam, avisos,
                await ImpedimentoAsync(fica, sai, ct).ConfigureAwait(false));
        }, ct).ConfigureAwait(false);
    }

    public async Task<Resultado> JuntarAsync(Guid ficaId, Guid saiId, string? motivo, CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDoAcesso.Gerenciar))
        {
            return Resultado.Falha(FraseSoMaster, null, MotivoDaFalha.SemPermissao);
        }

        if (!await CDML.Aplicacao.Recursos.RecursoNoMotor.LigadoAsync(recursos, CDML.Dominio.Recursos.RecursosDaClinica.JuntarProfissionais, ct).ConfigureAwait(false))
        {
            return Resultado.Falha("Juntar profissionais está desligado em Configuração › Recursos.", null);
        }

        await using var t = await transacao.AbrirAsync(ct).ConfigureAwait(false);
        var r = await ExecutarAsync(PermissoesDoAcesso.Gerenciar, async () =>
        {
            var m = (motivo ?? string.Empty).Trim();
            if (m.Length == 0)
            {
                throw new RegraVioladaException("Diga por que são a mesma pessoa (por exemplo: cadastrado de novo junto com o login).", "motivo");
            }

            if (m.Length > 300)
            {
                throw new RegraVioladaException("O motivo passa de 300 caracteres: resuma.", "motivo");
            }

            var (fica, sai) = await CadastrosAsync(ficaId, saiId, paraAlterar: true, ct).ConfigureAwait(false);
            if (await ImpedimentoAsync(fica, sai, ct).ConfigureAwait(false) is { } impedimento)
            {
                throw new RegraVioladaException(impedimento, "profissional");
            }

            // O acesso: um usuário, um profissional (índice único). O do que sai se solta primeiro, num salvamento próprio dentro da
            // mesma transação (antes de carregar o resto: o salvamento do meio solta o que estava carregado), e depois se liga ao que fica.
            var usuarioQueSai = await Dados.PrimeiroAsync(Dados.Ler<AgendaDoProfissional>().Where(a => a.Id == saiId).Select(a => a.UsuarioId), ct).ConfigureAwait(false);
            if (usuarioQueSai is not null)
            {
                var soltar = await Dados.PrimeiroAsync(Dados.Consultar<AgendaDoProfissional>().Where(a => a.Id == saiId), ct).ConfigureAwait(false);
                soltar!.LigarUsuario(null, Autor, Agora);
                await Dados.SalvarAsync(ct).ConfigureAwait(false);
                (fica, sai) = await CadastrosAsync(ficaId, saiId, paraAlterar: true, ct).ConfigureAwait(false);
            }

            var levou = new List<string>();
            foreach (var p in Passagens)
            {
                if (await p.Passar(Dados, saiId, ficaId, ct).ConfigureAwait(false) is > 0 and var n)
                {
                    levou.Add($"{n} {p.OQue}");
                }
            }

            foreach (var p in PassamSeOQueFicaNaoTem)
            {
                if (await p.Contar(Dados, ficaId, ct).ConfigureAwait(false) == 0 && await p.Passar(Dados, saiId, ficaId, ct).ConfigureAwait(false) is > 0 and var n)
                {
                    levou.Add($"{n} {p.OQue}");
                }
            }

            // CIDs favoritos: o que o cadastro que fica já tem não se repete (índice único por profissional e CID).
            var jaTem = (await Dados.ListarAsync(Dados.Ler<CidFavorito>().Where(c => c.ProfissionalId == ficaId).Select(c => c.Cid), ct).ConfigureAwait(false)).ToHashSet();
            var cids = await Dados.ListarAsync(Dados.Consultar<CidFavorito>().Where(c => c.ProfissionalId == saiId), ct).ConfigureAwait(false);
            cids.Where(c => !jaTem.Contains(c.Cid)).ToList().ForEach(c => c.TransferirProfissional(ficaId));

            // Atalhos de texto: o atalho que o cadastro que fica já tem vence (índice único por profissional e atalho); o repetido do que sai fica com ele.
            var atalhosDoQueFica = (await Dados.ListarAsync(Dados.Ler<AtalhoDeTexto>().Where(x => x.ProfissionalId == ficaId).Select(x => x.Atalho), ct).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);
            var atalhos = (await Dados.ListarAsync(Dados.Consultar<AtalhoDeTexto>().Where(x => x.ProfissionalId == saiId), ct).ConfigureAwait(false)).Where(x => !atalhosDoQueFica.Contains(x.Atalho)).ToList();
            atalhos.ForEach(x => x.TransferirProfissional(ficaId));
            if (atalhos.Count > 0) levou.Add($"{atalhos.Count} atalhos de texto");

            // O "como atende", a grade e o acesso do que sai, para o que fica (o que o que fica já tem nunca é sobrescrito).
            var agendaSai = await Dados.PrimeiroAsync(Dados.Consultar<AgendaDoProfissional>().Where(a => a.Id == saiId), ct).ConfigureAwait(false);
            var agendaFica = await Dados.PrimeiroAsync(Dados.Consultar<AgendaDoProfissional>().Where(a => a.Id == ficaId), ct).ConfigureAwait(false);
            if (agendaSai is not null)
            {
                if (agendaFica is null)
                {
                    agendaFica = AgendaDoProfissional.SemGrade(ficaId);
                    agendaFica.DefinirAtendimento(agendaSai.PorOrdemDeChegada, agendaSai.SalaPadraoId, Autor, Agora);
                    Dados.Adicionar(agendaFica);
                }

                if (agendaFica.Turnos.Count == 0 && agendaSai.Turnos.Count > 0)
                {
                    agendaFica.Definir(agendaSai.DuracaoEmMinutos, agendaSai.Turnos.Select(x => new TurnoDaAgenda(x.Dia, x.Inicio, x.Fim, x.PausaDe, x.PausaAte)).ToList(),
                        agendaFica.ProcedimentoDaConsulta ?? agendaSai.ProcedimentoDaConsulta, agendaFica.UsuarioId, Autor, Agora);
                    levou.Add("a grade da agenda");
                }

                if (usuarioQueSai is { } u && agendaFica.UsuarioId is null)
                {
                    agendaFica.LigarUsuario(u, Autor, Agora);
                    levou.Add("o acesso ao sistema");
                }
            }

            var estavaIncompleto = fica.Incompleto;
            var tinhaAssinatura = fica.AssinaturaArquivo is not null;
            fica.CompletarCom(sai);
            if (!tinhaAssinatura && fica.AssinaturaArquivo is not null)
            {
                levou.Add("a assinatura digitalizada");
            }

            if (estavaIncompleto && !fica.Incompleto)
            {
                levou.Add($"o registro {Registro(fica)}");
            }

            if (!fica.Ativo)
            {
                fica.Ativar();
            }

            if (fica.SemAcessoDeProposito && agendaFica?.UsuarioId is not null)
            {
                fica.DefinirSemAcessoDeProposito(false);
            }

            sai.MarcarJuntado(ficaId);
            var resumo = levou.Count == 0 ? "nada mais ligado a ele" : string.Join(", ", levou);
            Auditar("profissional.juntado", nameof(ProfissionalDaClinica), ficaId, $"Cadastro de {sai.Nome} ({Registro(sai)}) juntado em {fica.Nome}: {resumo}", m);
            Auditar("profissional.juntado-em", nameof(ProfissionalDaClinica), saiId, $"Este cadastro foi juntado em {fica.Nome} e desativado", m);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct).ConfigureAwait(false);
        if (r.Sucesso)
        {
            await t.ConfirmarAsync(ct).ConfigureAwait(false);
        }

        return r;
    }

    public Task<Resultado> SaoPessoasDiferentesAsync(Guid profissionalId, Guid outroId, CancellationToken ct = default)
    {
        var permissao = Usuario.Pode(PermissoesDoAcesso.Gerenciar) ? PermissoesDoAcesso.Gerenciar : PermissoesDoFaturamento.Configurar;
        return ExecutarAsync(permissao, async () =>
        {
            var (a, b) = await CadastrosAsync(profissionalId, outroId, paraAlterar: true, ct).ConfigureAwait(false);
            a.MarcarDiferenteDe(b.Id);
            b.MarcarDiferenteDe(a.Id);
            Auditar("profissional.outra-pessoa", nameof(ProfissionalDaClinica), a.Id, $"{a.Nome} ({Registro(a)}) e {b.Nome} ({Registro(b)}) são pessoas diferentes: o aviso de duplicado não volta");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);
    }

    public static string Registro(ProfissionalDaClinica p)
    {
        ArgumentNullException.ThrowIfNull(p);
        return p.Incompleto ? "registro a informar" : $"{p.Conselho} {p.NumeroNoConselho}/{p.UfDoConselho}";
    }

    private void ExigirVerACadastro()
    {
        if (!Usuario.Pode(PermissoesDoAcesso.Gerenciar))
        {
            ExigirLeitura(PermissoesDoFaturamento.Ver);
        }
    }

    private async Task<(ProfissionalDaClinica Fica, ProfissionalDaClinica Sai)> CadastrosAsync(Guid ficaId, Guid saiId, bool paraAlterar, CancellationToken ct)
    {
        if (ficaId == saiId)
        {
            throw new RegraVioladaException("Escolha dois cadastros diferentes.", "profissional");
        }

        var q = paraAlterar ? Dados.Consultar<ProfissionalDaClinica>() : Dados.Ler<ProfissionalDaClinica>();
        var fica = await ObterAsync(q.Where(p => p.Id == ficaId), "O cadastro que fica não foi encontrado: recarregue a tela.", "profissional", ct).ConfigureAwait(false);
        var sai = await ObterAsync(q.Where(p => p.Id == saiId), "O cadastro que sai não foi encontrado: recarregue a tela.", "profissional", ct).ConfigureAwait(false);
        return (fica, sai);
    }

    /// <summary>O que impede a junção, em português de clínica (nulo: pode).</summary>
    private async Task<string?> ImpedimentoAsync(ProfissionalDaClinica fica, ProfissionalDaClinica sai, CancellationToken ct)
    {
        if (sai.JuntadoEmId is not null)
        {
            return $"O cadastro de {sai.Nome} já foi juntado em outro.";
        }

        if (fica.JuntadoEmId is not null)
        {
            return $"O cadastro de {fica.Nome} já foi juntado em outro: escolha o que ficou.";
        }

        var hoje = Hoje;
        if (await Dados.ExisteAsync(Dados.Ler<Agendamento>().Where(x => x.ProfissionalId == sai.Id && x.Data == hoje
                && (x.Situacao == SituacaoDoAgendamento.Chegou || x.Situacao == SituacaoDoAgendamento.EmAtendimento)), ct).ConfigureAwait(false))
        {
            return $"{sai.Nome} tem paciente na clínica agora: junte depois do atendimento.";
        }

        // Só o fechamento do mês é um por profissional e mês (índice único); os do dia (item 18) passam juntos sem conflito.
        var fechados = await Dados.ListarAsync(Dados.Ler<FechamentoDeRepasse>().Where(f => (f.ProfissionalId == fica.Id || f.ProfissionalId == sai.Id) && f.Dia == null && f.EstornadoEm == null)
            .Select(f => new { f.ProfissionalId, f.Ano, f.Mes }), ct).ConfigureAwait(false);
        if (fechados.GroupBy(f => (f.Ano, f.Mes)).FirstOrDefault(g => g.Select(x => x.ProfissionalId).Distinct().Count() > 1) is { } mes)
        {
            return $"Os dois têm repasse fechado em {mes.Key.Mes:00}/{mes.Key.Ano}: estorne um dos fechamentos em Repasses antes de juntar.";
        }

        return null;
    }
}
