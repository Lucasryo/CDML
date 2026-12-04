using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Aplicacao.Cadastros.Especialidades;

namespace CDML.Aplicacao.Faturamento.Servicos;

/// <summary>Carteirinhas dos pacientes por convênio e profissionais da clínica, e o preenchimento da nova guia por eles.</summary>
public sealed class ServicoDeCadastrosDoFaturamento(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDeCadastrosDoFaturamento
{
    public Task<Resultado<Guid>> IncluirCarteirinhaAsync(DadosDaCarteirinha dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Lancar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var paciente = await ObterAsync(Dados.Ler<Contraparte>().Where(c => c.Id == dados.PacienteId), "Paciente não encontrado.", "paciente", ct).ConfigureAwait(false);
            if (paciente.Tipo != TipoDeContraparte.Paciente)
            {
                throw new RegraVioladaException($"{paciente.Nome} não está cadastrado como paciente.", "paciente");
            }

            await ObterAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Id == dados.ConvenioId), "Convênio não encontrado.", "convenio", ct).ConfigureAwait(false);
            var carteirinha = CarteirinhaDoPaciente.Criar(dados.PacienteId, dados.ConvenioId, dados.Numero, dados.Validade, Autor, Agora);
            var numero = carteirinha.Numero;
            if (await Dados.ExisteAsync(Dados.Ler<CarteirinhaDoPaciente>().Where(c => c.PacienteId == dados.PacienteId && c.ConvenioId == dados.ConvenioId && c.Numero == numero), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("Esta carteirinha já está no cadastro do paciente neste convênio.", "numero");
            }

            Dados.Adicionar(carteirinha);
            Auditar("carteirinha.incluida", nameof(CarteirinhaDoPaciente), carteirinha.Id, $"Carteirinha de {paciente.Nome} incluída" + (carteirinha.Validade is { } v ? $", válida até {v:dd/MM/yyyy}" : string.Empty));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return carteirinha.Id;
        }, ct);

    public Task<Resultado> AlterarCarteirinhaAsync(Guid carteirinhaId, string numero, DateOnly? validade, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Lancar, async () =>
        {
            var c = await ObterAsync(Dados.Consultar<CarteirinhaDoPaciente>().Where(x => x.Id == carteirinhaId), "Carteirinha não encontrada.", null, ct).ConfigureAwait(false);
            c.Alterar(numero, validade);
            Auditar("carteirinha.alterada", nameof(CarteirinhaDoPaciente), c.Id, "Carteirinha alterada" + (validade is { } v ? $", válida até {v:dd/MM/yyyy}" : string.Empty));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> DefinirCarteirinhaAtivaAsync(Guid carteirinhaId, bool ativa, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Lancar, async () =>
        {
            var c = await ObterAsync(Dados.Consultar<CarteirinhaDoPaciente>().Where(x => x.Id == carteirinhaId), "Carteirinha não encontrada.", null, ct).ConfigureAwait(false);
            if (ativa)
            {
                c.Ativar();
            }
            else
            {
                c.Desativar();
            }

            Auditar(ativa ? "carteirinha.ativada" : "carteirinha.desativada", nameof(CarteirinhaDoPaciente), c.Id, ativa ? "Carteirinha reativada" : "Carteirinha desativada");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<IReadOnlyList<ItemDeCarteirinha>> ListarCarteirinhasAsync(Guid pacienteId, bool incluirInativas = false, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFaturamento.Ver);
        var hoje = Hoje;
        var q = Dados.Ler<CarteirinhaDoPaciente>().Where(c => c.PacienteId == pacienteId);
        if (!incluirInativas)
        {
            q = q.Where(c => c.Ativa);
        }

        var lista = await Dados.ListarAsync(
            from c in q
            join cv in Dados.Ler<ConvenioDeFaturamento>() on c.ConvenioId equals cv.Id
            join p in Dados.Ler<Contraparte>() on cv.ContraparteId equals p.Id
            orderby c.Ativa descending, c.CriadaEm descending
            select new { C = c, Convenio = p.Nome },
            ct).ConfigureAwait(false);
        return lista.Select(x => new ItemDeCarteirinha(x.C.Id, x.C.PacienteId, x.C.ConvenioId, x.Convenio, x.C.Numero, x.C.Validade, x.C.Validade is { } v && v < hoje, x.C.Ativa)).ToList();
    }

    public Task<Resultado<Guid>> CriarProfissionalAsync(DadosDoProfissional dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Configurar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            await ConferirContraparteAsync(dados.ContraparteId, ct).ConfigureAwait(false);
            var especialidade = await EscolhaDeEspecialidade.ConferirAsync(Dados, dados.Especialidade, null, ct).ConfigureAwait(false);
            var p = ProfissionalDaClinica.Criar(dados.Nome, dados.Conselho, dados.NumeroNoConselho, dados.UfDoConselho, dados.Cbo, especialidade, dados.ContraparteId, Agora);
            await ConferirRegistroUnicoAsync(p, ct).ConfigureAwait(false);
            Dados.Adicionar(p);
            Auditar("profissional.criado", nameof(ProfissionalDaClinica), p.Id, $"Profissional {p.Nome} ({p.Conselho} {p.NumeroNoConselho}/{p.UfDoConselho}) cadastrado");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return p.Id;
        }, ct);

    public Task<Resultado> AlterarProfissionalAsync(Guid profissionalId, DadosDoProfissional dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Configurar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            await ConferirContraparteAsync(dados.ContraparteId, ct).ConfigureAwait(false);
            var p = await ObterAsync(Dados.Consultar<ProfissionalDaClinica>().Where(x => x.Id == profissionalId), "Profissional não encontrado.", null, ct).ConfigureAwait(false);
            var especialidade = await EscolhaDeEspecialidade.ConferirAsync(Dados, dados.Especialidade, p.Especialidade, ct).ConfigureAwait(false);
            var registroAntes = (p.Conselho, p.NumeroNoConselho, p.UfDoConselho);
            p.Alterar(dados.Nome, dados.Conselho, dados.NumeroNoConselho, dados.UfDoConselho, dados.Cbo, especialidade, dados.ContraparteId);
            await ConferirRegistroUnicoAsync(p, ct, registroAntes != (p.Conselho, p.NumeroNoConselho, p.UfDoConselho)).ConfigureAwait(false);
            Auditar("profissional.alterado", nameof(ProfissionalDaClinica), p.Id, $"Profissional {p.Nome} alterado");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> DefinirProfissionalAtivoAsync(Guid profissionalId, bool ativo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Configurar, async () =>
        {
            var p = await ObterAsync(Dados.Consultar<ProfissionalDaClinica>().Where(x => x.Id == profissionalId), "Profissional não encontrado.", null, ct).ConfigureAwait(false);
            if (ativo)
            {
                p.Ativar();
            }
            else
            {
                p.Desativar();
            }

            Auditar(ativo ? "profissional.ativado" : "profissional.desativado", nameof(ProfissionalDaClinica), p.Id, $"Profissional {p.Nome} {(ativo ? "reativado" : "desativado")}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<IReadOnlyList<ItemDeProfissional>> ListarProfissionaisAsync(bool incluirInativos = false, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFaturamento.Ver);
        var q = Dados.Ler<ProfissionalDaClinica>();
        if (!incluirInativos)
        {
            q = q.Where(p => p.Ativo);
        }

        return await Dados.ListarAsync(q.OrderBy(p => p.Nome)
            .Select(p => new ItemDeProfissional(p.Id, p.Nome, p.Conselho, p.NumeroNoConselho, p.UfDoConselho, p.Cbo, p.Especialidade, p.ContraparteId, p.Ativo)), ct).ConfigureAwait(false);
    }

    public async Task<PreenchimentoDaGuia?> PreencherNovaGuiaAsync(Guid pacienteId, Guid? convenioId = null, Guid? profissionalId = null, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFaturamento.Ver);
        var paciente = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId && c.Tipo == TipoDeContraparte.Paciente).Select(c => c.Nome), ct).ConfigureAwait(false);
        if (paciente is null)
        {
            return null;
        }

        var carteirinhas = await ListarCarteirinhasAsync(pacienteId, false, ct).ConfigureAwait(false);
        var convenio = convenioId;
        if (convenio is null)
        {
            // Sem convênio pedido: só preenche se houver um convênio só com carteirinha ativa (nunca um palpite).
            var convenios = carteirinhas.Select(c => c.ConvenioId).Distinct().ToList();
            convenio = convenios.Count == 1 ? convenios[0] : null;
        }

        var carteirinha = convenio is { } cv ? carteirinhas.FirstOrDefault(c => c.ConvenioId == cv) : null;
        ProfissionalDaGuia? profissional = null;
        if (profissionalId is { } pid)
        {
            profissional = (await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == pid && p.Ativo), ct).ConfigureAwait(false))?.ParaGuia();
        }

        return new PreenchimentoDaGuia(pacienteId, paciente, convenio, carteirinha?.Numero, carteirinha?.Validade, carteirinhas, profissional);
    }

    private async Task ConferirContraparteAsync(Guid? contraparteId, CancellationToken ct)
    {
        if (contraparteId is { } id)
        {
            var c = await ObterAsync(Dados.Ler<Contraparte>().Where(x => x.Id == id), "Cadastro do profissional não encontrado.", "contraparte", ct).ConfigureAwait(false);
            if (c.Tipo != TipoDeContraparte.Profissional)
            {
                throw new RegraVioladaException($"{c.Nome} não está cadastrado como profissional.", "contraparte");
            }
        }
    }

    /// <summary>
    /// v111: o mesmo conselho, número e UF não entra duas vezes. O número se compara só pelos números e sem o prefixo da UF ("52 12345"
    /// e "12345" são o mesmo: <see cref="ProfissionaisParecidos.MesmoNumero"/>). O cadastro juntado em outro não conta. No alterar, a
    /// comparação larga só vale quando o registro mudou (dois antigos parecidos se resolvem juntando, não travando o editar).
    /// </summary>
    private async Task ConferirRegistroUnicoAsync(ProfissionalDaClinica p, CancellationToken ct, bool registroMudou = true)
    {
        var outros = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(x => x.Id != p.Id && x.JuntadoEmId == null && x.Conselho == p.Conselho && x.UfDoConselho == p.UfDoConselho)
            .Select(x => new { x.Nome, x.NumeroNoConselho }), ct).ConfigureAwait(false);
        if (outros.FirstOrDefault(x => x.NumeroNoConselho == p.NumeroNoConselho || registroMudou && ProfissionaisParecidos.MesmoNumero(x.NumeroNoConselho, p.NumeroNoConselho)) is { } igual)
        {
            throw new RegraVioladaException($"Já existe profissional com {p.Conselho} {igual.NumeroNoConselho}/{p.UfDoConselho}: {igual.Nome}. Use esse cadastro.", "numeroNoConselho");
        }
    }
}
