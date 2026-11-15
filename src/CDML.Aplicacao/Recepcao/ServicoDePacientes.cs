using System.Globalization;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Filtros;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// O cadastro do paciente na recepção, sobre a MESMA pessoa do faturamento e do financeiro: a contraparte do tipo Paciente
/// (nome civil, CPF, contato, consentimento) e a ficha da recepção (<see cref="Paciente"/>, mesmo Id). A carteirinha é a mesma
/// do faturamento. Os dois (contraparte e ficha) e a trilha entram num salvamento só.
/// </summary>
public sealed class ServicoDePacientes(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDePacientes
{
    public async Task<IReadOnlyList<PacienteNaLista>> BuscarAsync(string? texto, int limite = 50, CancellationToken ct = default) =>
        (await ListarAsync(texto, FiltroDePacientes.Nenhum, limite, ct).ConfigureAwait(false)).Itens;

    public async Task<ListaFiltrada<PacienteNaLista>> ListarAsync(string? texto, FiltroDePacientes filtro, int limite = 50, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        ArgumentNullException.ThrowIfNull(filtro);
        var todos = from c in Dados.Ler<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Paciente && c.Ativa)
                    join f in Dados.Ler<Paciente>() on c.Id equals f.Id into fichas
                    from f in fichas.DefaultIfEmpty()
                    select new LinhaDaBusca
                    {
                        Id = c.Id, Nome = c.Nome, NomeSocial = f == null ? null : f.NomeSocial, Nascimento = f == null ? null : f.DataDeNascimento,
                        Documento = c.Documento, Telefone = c.Telefone, TemFicha = f != null, PreCadastro = f != null && f.PreCadastro, CriadaEm = c.CriadaEm,
                        OutroTelefone = f == null ? null : f.TelefoneSecundario, ConsenteWhatsApp = c.Consentimento.WhatsApp,
                    };
        var q = Filtrar(todos, filtro);
        var carteirinhas = Dados.Ler<CarteirinhaDoPaciente>();
        var t = (texto ?? string.Empty).Trim();
        var digitos = new string(t.Where(char.IsAsciiDigit).ToArray());
        var temLetra = t.Any(char.IsLetter);
        if (t.Length > 0)
        {
            if (DateOnly.TryParseExact(t, ["dd/MM/yyyy", "d/M/yyyy", "dd/MM/yy"], CultureInfo.GetCultureInfo("pt-BR"), DateTimeStyles.None, out var nascimento))
            {
                q = q.Where(l => l.Nascimento == nascimento);
            }
            else if (!temLetra && digitos.Length >= 4)
            {
                q = q.Where(l => (l.Documento != null && l.Documento.Contains(digitos))
                    || (l.Telefone != null && l.Telefone.Replace("(", string.Empty).Replace(")", string.Empty).Replace(" ", string.Empty).Replace("-", string.Empty).Replace("+", string.Empty).Contains(digitos))
                    || carteirinhas.Any(k => k.PacienteId == l.Id && k.Numero.Contains(digitos)));
            }
            else
            {
                var termo = t.ToUpper(PtBr);
#pragma warning disable CA1304, CA1311, CA1862 // ToUpper dentro de expressão traduzida para SQL (upper do PostgreSQL).
                q = q.Where(l => l.Nome.ToUpper().Contains(termo) || (l.NomeSocial != null && l.NomeSocial.ToUpper().Contains(termo))
                    || carteirinhas.Any(k => k.PacienteId == l.Id && k.Numero.ToUpper().Contains(termo)));
#pragma warning restore CA1304, CA1311, CA1862
            }
        }

        var ordenada = t.Length == 0 ? q.OrderByDescending(l => l.CriadaEm) : q.OrderBy(l => l.Nome);
        var corte = Math.Clamp(limite, 1, 200);
        var total = await Dados.ContarAsync(todos, ct).ConfigureAwait(false);
        List<LinhaDaBusca> linhas;
        int encontrados;
        if (filtro.SemCelular)
        {
            // "Sem celular" segue a regra do WhatsApp (TelefoneCelular), que não vira SQL: o resto do filtro já cortou no banco.
            var candidatos = await Dados.ListarAsync(ordenada, ct).ConfigureAwait(false);
            var semCelular = candidatos.Where(l => !TelefoneCelular.EhCelular(l.Telefone) && !TelefoneCelular.EhCelular(l.OutroTelefone)).ToList();
            encontrados = semCelular.Count;
            linhas = semCelular.Take(corte).ToList();
        }
        else
        {
            encontrados = filtro.Ativo || t.Length > 0 ? await Dados.ContarAsync(q, ct).ConfigureAwait(false) : total;
            linhas = await Dados.ListarAsync(ordenada.Take(corte), ct).ConfigureAwait(false);
        }

        if (linhas.Count == 0)
        {
            return new ListaFiltrada<PacienteNaLista>([], encontrados, total);
        }

        var ids = linhas.Select(l => l.Id).ToList();
        var nomes = await NomesDosConveniosAsync(ct).ConfigureAwait(false);
        var convenios = (await CarteirinhasAsync(ids, ct).ConfigureAwait(false)).Where(c => c.Ativa)
            .ToLookup(c => c.PacienteId, c => nomes.GetValueOrDefault(c.ConvenioId));
        var hoje = Hoje;
        var proximos = (await Dados.ListarAsync(Dados.Ler<Agendamento>()
                .Where(a => ids.Contains(a.PacienteId) && a.Data >= hoje && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado))
                .Select(a => new { a.PacienteId, a.Data }), ct).ConfigureAwait(false))
            .GroupBy(a => a.PacienteId).ToDictionary(g => g.Key, g => g.Min(a => a.Data));
        var itens = linhas.Select(l => new PacienteNaLista(l.Id, Paciente.NomeParaChamar(l.Nome, l.NomeSocial), l.Nome, l.Nascimento,
                l.Documento is { Length: 11 } cpf ? DocumentoFiscal.Ler(cpf).Formatado : null, l.Telefone,
                convenios[l.Id].Where(n => n is not null).Distinct().ToList() is { Count: > 0 } cs ? string.Join(", ", cs) : null,
                proximos.TryGetValue(l.Id, out var p) ? p : null, !l.TemFicha || l.Nascimento is null || l.PreCadastro))
            .ToList();
        return new ListaFiltrada<PacienteNaLista>(itens, encontrados, total);
    }

    /// <summary>
    /// O filtro da lista de pacientes no banco (ver <see cref="FiltroDePacientes"/>): cada critério vira uma condição da consulta,
    /// para a lista e a contagem baterem com qualquer paginação. "Sem celular" fica para depois (regra do WhatsApp, em memória).
    /// </summary>
    private IQueryable<LinhaDaBusca> Filtrar(IQueryable<LinhaDaBusca> q, FiltroDePacientes filtro)
    {
        if (filtro.Convenios.Count > 0)
        {
            var convenios = filtro.Convenios.ToList();
            var carteirinhas = Dados.Ler<CarteirinhaDoPaciente>();
            q = q.Where(l => carteirinhas.Any(k => k.PacienteId == l.Id && k.Ativa && convenios.Contains(k.ConvenioId)));
        }

        var agendamentos = Dados.Ler<Agendamento>();
        if (filtro.ComFaltas)
        {
            q = q.Where(l => agendamentos.Any(a => a.PacienteId == l.Id && a.Situacao == SituacaoDoAgendamento.Faltou));
        }

        if (filtro.SemConsentimentoDeWhatsApp)
        {
            q = q.Where(l => !l.ConsenteWhatsApp);
        }

        if (filtro.CadastroIncompleto)
        {
            q = q.Where(l => !l.TemFicha || l.Nascimento == null || l.PreCadastro);
        }

        // O ÚLTIMO atendimento cai no período: há atendimento dentro dele e nenhum depois do fim.
        if (filtro.UltimoAtendimento is { Ativo: true } periodo)
        {
            var de = periodo.De ?? DateOnly.MinValue;
            var ate = periodo.Ate ?? DateOnly.MaxValue;
            q = q.Where(l => agendamentos.Any(a => a.PacienteId == l.Id && a.Situacao == SituacaoDoAgendamento.Atendido && a.Data >= de && a.Data <= ate)
                && !agendamentos.Any(a => a.PacienteId == l.Id && a.Situacao == SituacaoDoAgendamento.Atendido && a.Data > ate));
        }

        return q;
    }

    public async Task<FichaDoPaciente?> ObterAsync(Guid pacienteId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var c = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(x => x.Id == pacienteId && x.Tipo == TipoDeContraparte.Paciente), ct).ConfigureAwait(false);
        if (c is null)
        {
            return null;
        }

        var f = await Dados.PrimeiroAsync(Dados.Ler<Paciente>().Where(x => x.Id == pacienteId), ct).ConfigureAwait(false);
        var nomes = await NomesDosConveniosAsync(ct).ConfigureAwait(false);
        var hoje = Hoje;
        var carteirinhas = (await Dados.ListarAsync(Dados.Ler<CarteirinhaDoPaciente>().Where(k => k.PacienteId == pacienteId), ct).ConfigureAwait(false))
            .OrderByDescending(k => k.Ativa).ThenByDescending(k => k.CriadaEm)
            .Select(k => new CarteirinhaNaFicha(k.Id, k.ConvenioId, nomes.GetValueOrDefault(k.ConvenioId) ?? "Convênio", k.Numero, k.Validade, k.Validade < hoje, k.Ativa))
            .ToList();
        // O histórico inteiro (os mais recentes primeiro), com faltas e cancelamentos — quem cancelou e por quê.
        var agendamentos = (await Dados.ListarAsync(
                from a in Dados.Ler<Agendamento>().Where(a => a.PacienteId == pacienteId)
                join p in Dados.Ler<ProfissionalDaClinica>() on a.ProfissionalId equals p.Id
                orderby a.Data descending, a.Inicio descending
                select new AgendamentoNaFicha(a.Id, a.Data, a.Inicio, p.Nome, a.Tipo, a.Situacao, a.Encaixe, a.SemHorario, a.MotivoDoCancelamento, a.CanceladoPorNome, a.CanceladoEm), ct)
            .ConfigureAwait(false)).Take(200).ToList();
        var declaracoes = (await Dados.ListarAsync(
                from d in Dados.Ler<DeclaracaoEmitida>().Where(d => d.PacienteId == pacienteId)
                join a in Dados.Ler<Agendamento>() on d.AgendamentoId equals a.Id
                select new DeclaracaoNaFicha(d.AgendamentoId, d.Codigo, a.Data, d.EmitidaEm, d.EmitidaPorNome), ct).ConfigureAwait(false))
            .OrderByDescending(d => d.EmitidaEm).ToList();
        var contatos = (await Dados.ListarAsync(Dados.Ler<ContatoComPaciente>().Where(x => x.PacienteId == pacienteId)
                .Select(x => new ContatoNaFicha(x.Id, x.Meio, x.Resumo, x.RegistradoEm, x.RegistradoPorNome)), ct).ConfigureAwait(false))
            .OrderByDescending(x => x.Em).ToList();
        var mesclados = await Dados.ListarAsync(
            from m in Dados.Ler<Paciente>().Where(m => m.MescladoNoId == pacienteId)
            join cm in Dados.Ler<Contraparte>() on m.Id equals cm.Id
            select new MescladoNaFicha(m.Id, cm.Nome, m.MescladoEm!.Value, m.MescladoPorNome ?? string.Empty), ct).ConfigureAwait(false);

        // A autorização das guias: a recepção vê só "com senha"/"sem senha"; o faturamento vê número, senha e situação. Nunca valor.
        var detalhe = Usuario.Pode(PermissoesDoFaturamento.Ver);
        var guias = (await Dados.ListarAsync(Dados.Ler<Guia>().Where(g => g.PacienteId == pacienteId)
                .Select(g => new { g.Id, g.DataDoAtendimento, g.ConvenioId, g.SenhaDaAutorizacao, g.ValidadeDaSenha, g.Numero, g.Situacao }), ct).ConfigureAwait(false))
            .OrderByDescending(g => g.DataDoAtendimento)
            .Select(g => new GuiaNaFicha(g.Id, g.DataDoAtendimento, nomes.GetValueOrDefault(g.ConvenioId) ?? "Convênio", !string.IsNullOrWhiteSpace(g.SenhaDaAutorizacao),
                detalhe ? g.Numero.ToString(CultureInfo.InvariantCulture) : null, detalhe ? g.SenhaDaAutorizacao : null, detalhe ? g.ValidadeDaSenha : null,
                detalhe ? CDML.Aplicacao.Faturamento.Servicos.Conferencia.Rotulo(g.Situacao) : null))
            .ToList();
        var dados = new DadosDoPaciente(c.Nome, f?.NomeSocial, f?.DataDeNascimento, c.DocumentoFormatado, f?.Sexo ?? SexoDoPaciente.NaoInformado, c.Telefone,
            f?.TelefoneSecundario, c.Email, c.Endereco, c.Consentimento.WhatsApp, c.Consentimento.Sms, c.Consentimento.Email, c.Consentimento.Origem,
            f?.ResponsavelNome, f?.ResponsavelParentesco, f?.ResponsavelTelefone, f?.ResponsavelCpf is { } rc ? DocumentoFiscal.Ler(rc).Formatado : null, f?.ObservacaoAdministrativa);
        var nascimento = f?.DataDeNascimento;
        return new FichaDoPaciente(c.Id, dados, c.DocumentoFormatado, nascimento is { } n ? Paciente.Idade(n, hoje) : null, Paciente.MenorDeIdade(nascimento, hoje),
            c.Consentimento.RegistradoEm, c.Consentimento.RegistradoPor, carteirinhas, agendamentos, f?.CriadoPorNome ?? "Cadastro do financeiro", f?.CriadoEm ?? c.CriadaEm,
            agendamentos.Count(a => a.Situacao == SituacaoDoAgendamento.Faltou), agendamentos.Count(a => a.Situacao == SituacaoDoAgendamento.Cancelado),
            declaracoes, contatos, guias, detalhe, f?.PreCadastro ?? false, mesclados);
    }

    public async Task<IReadOnlyList<PossivelRepeticao>> PossiveisRepeticoesAsync(string? nome, DateOnly? nascimento, Guid? ignorar = null, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        return await RepeticoesAsync(nome, nascimento, ignorar, ct).ConfigureAwait(false);
    }

    public Task<Resultado<Guid>> CadastrarAsync(DadosDoPaciente dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.CadastrarPaciente, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var cpf = await ConferirCpfAsync(dados.Cpf, null, ct).ConfigureAwait(false);
            await ConferirHomonimoAsync(dados, null, ct).ConfigureAwait(false);
            var contraparte = Contraparte.Criar(TipoDeContraparte.Paciente, dados.Nome, cpf, Agora);
            AplicarContato(contraparte, dados);
            var ficha = Paciente.Criar(contraparte, Ficha(dados), Hoje, Autor, Agora);
            Dados.Adicionar(contraparte);
            Dados.Adicionar(ficha);
            Auditar("paciente.cadastrado", nameof(Paciente), ficha.Id, $"Paciente {contraparte.Nome} cadastrado na recepção");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return ficha.Id;
        }, ct);

    public Task<Resultado<Guid>> PreCadastrarAsync(DadosDoPreCadastro dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.CadastrarPaciente, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            if (string.IsNullOrWhiteSpace(dados.Nome))
            {
                throw new RegraVioladaException("Informe o nome completo, como no documento.", "nome");
            }

            if (dados.DataDeNascimento is null)
            {
                throw new RegraVioladaException("Informe a data de nascimento: ela separa homônimos e dá a prioridade pela idade.", "dataDeNascimento");
            }

            if (string.IsNullOrWhiteSpace(dados.Telefone))
            {
                throw new RegraVioladaException("Informe um telefone para contato (do responsável, se for criança).", "telefone");
            }

            var completo = new DadosDoPaciente(dados.Nome.Trim(), null, dados.DataDeNascimento, null, SexoDoPaciente.NaoInformado, dados.Telefone, null, null, null,
                false, false, false, null, dados.ResponsavelNome, null, null, null, null, dados.ConfirmarHomonimo);
            await ConferirHomonimoAsync(completo, null, ct).ConfigureAwait(false);
            var contraparte = Contraparte.Criar(TipoDeContraparte.Paciente, completo.Nome, null, Agora);
            contraparte.DefinirContato(null, Paciente.Telefone(dados.Telefone, "telefone"), null);
            var ficha = Paciente.PreCadastrar(contraparte, Ficha(completo), Hoje, Autor, Agora);
            Dados.Adicionar(contraparte);
            Dados.Adicionar(ficha);
            Auditar("paciente.pre-cadastro", nameof(Paciente), ficha.Id, $"Pré-cadastro de {contraparte.Nome} no balcão (ficha incompleta)");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return ficha.Id;
        }, ct);

    public Task<Resultado<Guid>> RegistrarContatoAsync(Guid pacienteId, MeioDeContato meio, string? resumo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.CadastrarPaciente, async () =>
        {
            var paciente = await ObterAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId && c.Tipo == TipoDeContraparte.Paciente),
                "Paciente não encontrado: recarregue a tela.", "paciente", ct).ConfigureAwait(false);
            var contato = ContatoComPaciente.Registrar(pacienteId, meio, resumo, Autor, Agora);
            Dados.Adicionar(contato);
            Auditar("paciente.contato", nameof(ContatoComPaciente), contato.Id, $"Contato com {paciente.Nome} ({ContatoComPaciente.Rotulo(meio)}) registrado");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return contato.Id;
        }, ct);

    public Task<Resultado> AlterarAsync(Guid pacienteId, DadosDoPaciente dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.CadastrarPaciente, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var contraparte = await ObterAsync(Dados.Consultar<Contraparte>().Where(c => c.Id == pacienteId && c.Tipo == TipoDeContraparte.Paciente),
                "Paciente não encontrado: recarregue a lista.", null, ct).ConfigureAwait(false);
            var cpf = await ConferirCpfAsync(dados.Cpf, pacienteId, ct).ConfigureAwait(false);
            if (!string.Equals(contraparte.Nome, dados.Nome?.Trim(), StringComparison.Ordinal))
            {
                await ConferirHomonimoAsync(dados, pacienteId, ct).ConfigureAwait(false);
            }

            contraparte.DefinirIdentificacao(dados.Nome ?? string.Empty, contraparte.NomeFantasia, cpf);
            AplicarContato(contraparte, dados);
            var ficha = await Dados.PrimeiroAsync(Dados.Consultar<Paciente>().Where(p => p.Id == pacienteId), ct).ConfigureAwait(false);
            if (ficha is null)
            {
                // Paciente que nasceu no faturamento ou no financeiro: a ficha da recepção começa agora, na mesma pessoa.
                Dados.Adicionar(Paciente.Criar(contraparte, Ficha(dados), Hoje, Autor, Agora));
            }
            else
            {
                ficha.Alterar(Ficha(dados), Hoje, Autor, Agora);
            }

            Auditar("paciente.alterado", nameof(Paciente), pacienteId, $"Ficha de {contraparte.Nome} alterada na recepção");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<Guid>> IncluirCarteirinhaAsync(Guid pacienteId, Guid convenioId, string? numero, DateOnly? validade, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.CadastrarPaciente, async () =>
        {
            var paciente = await ObterAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId && c.Tipo == TipoDeContraparte.Paciente),
                "Paciente não encontrado.", "paciente", ct).ConfigureAwait(false);
            await ObterAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Id == convenioId), "Escolha o convênio.", "convenio", ct).ConfigureAwait(false);
            var carteirinha = CarteirinhaDoPaciente.Criar(pacienteId, convenioId, numero ?? string.Empty, validade, Autor, Agora);
            var n = carteirinha.Numero;
            if (await Dados.ExisteAsync(Dados.Ler<CarteirinhaDoPaciente>().Where(c => c.PacienteId == pacienteId && c.ConvenioId == convenioId && c.Numero == n), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("Esta carteirinha já está no cadastro do paciente neste convênio.", "numero");
            }

            Dados.Adicionar(carteirinha);
            Auditar("carteirinha.incluida", nameof(CarteirinhaDoPaciente), carteirinha.Id,
                $"Carteirinha de {paciente.Nome} incluída pela recepção" + (validade is { } v ? $", válida até {v:dd/MM/yyyy}" : string.Empty));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return carteirinha.Id;
        }, ct);

    public Task<Resultado> AlterarCarteirinhaAsync(Guid carteirinhaId, string? numero, DateOnly? validade, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.CadastrarPaciente, async () =>
        {
            var c = await ObterAsync(Dados.Consultar<CarteirinhaDoPaciente>().Where(x => x.Id == carteirinhaId), "Carteirinha não encontrada.", null, ct).ConfigureAwait(false);
            c.Alterar(numero ?? string.Empty, validade);
            Auditar("carteirinha.alterada", nameof(CarteirinhaDoPaciente), c.Id, "Carteirinha alterada pela recepção" + (validade is { } v ? $", válida até {v:dd/MM/yyyy}" : string.Empty));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> DesativarCarteirinhaAsync(Guid carteirinhaId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.CadastrarPaciente, async () =>
        {
            var c = await ObterAsync(Dados.Consultar<CarteirinhaDoPaciente>().Where(x => x.Id == carteirinhaId), "Carteirinha não encontrada.", null, ct).ConfigureAwait(false);
            c.Desativar();
            Auditar("carteirinha.desativada", nameof(CarteirinhaDoPaciente), c.Id, "Carteirinha desativada pela recepção");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<IReadOnlyList<ConvenioDaRecepcao>> ConveniosAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var lista = await Dados.ListarAsync(
            from cv in Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Situacao == SituacaoDoConvenio.Ativo)
            join p in Dados.Ler<Contraparte>() on cv.ContraparteId equals p.Id
            select new ConvenioDaRecepcao(cv.Id, p.Nome), ct).ConfigureAwait(false);
        return lista.OrderBy(c => c.Nome, StringComparer.Create(PtBr, true)).ToList();
    }

    private static FichaInformada Ficha(DadosDoPaciente d) =>
        new(d.NomeSocial, d.DataDeNascimento, d.Sexo, d.TelefoneSecundario, d.ResponsavelNome, d.ResponsavelParentesco, d.ResponsavelTelefone, d.ResponsavelCpf, d.ObservacaoAdministrativa);

    /// <summary>Contato na contraparte; o consentimento só se registra de novo quando muda (guarda quem e quando registrou).</summary>
    private void AplicarContato(Contraparte contraparte, DadosDoPaciente d)
    {
        contraparte.DefinirContato(d.Email, d.Telefone, d.Endereco);
        var atual = contraparte.Consentimento;
        var origem = string.IsNullOrWhiteSpace(d.OrigemDoConsentimento) ? null : d.OrigemDoConsentimento.Trim();
        if (atual.Email == d.ConsenteEmail && atual.WhatsApp == d.ConsenteWhatsApp && atual.Sms == d.ConsenteSms && atual.Origem == origem)
        {
            return;
        }

        contraparte.DefinirConsentimento(ConsentimentoDeComunicacao.Registrar(d.ConsenteEmail, d.ConsenteWhatsApp, d.ConsenteSms, origem, Autor, Agora));
    }

    /// <summary>CPF de paciente: 11 números válidos, sem repetir outro paciente. Vazio é aceito (bebê, estrangeiro).</summary>
    private async Task<string?> ConferirCpfAsync(string? cpf, Guid? proprio, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(cpf))
        {
            return null;
        }

        if (!DocumentoFiscal.TentarLer(cpf, out var lido, out var erro))
        {
            throw new RegraVioladaException(erro!.Replace("Informe o CPF ou o CNPJ.", "Informe o CPF.", StringComparison.Ordinal), "cpf");
        }

        if (lido!.Tipo != TipoDeDocumento.Cpf)
        {
            throw new RegraVioladaException("Paciente usa CPF (11 números).", "cpf");
        }

        var numero = lido.Numero;
        var outro = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>()
            .Where(c => c.Tipo == TipoDeContraparte.Paciente && c.Documento == numero && (proprio == null || c.Id != proprio))
            .Select(c => c.Nome), ct).ConfigureAwait(false);
        return outro is not null
            ? throw new RegraVioladaException($"Este CPF já é de {outro}: busque o paciente na lista em vez de cadastrar de novo.", "cpf")
            : numero;
    }

    private async Task ConferirHomonimoAsync(DadosDoPaciente d, Guid? proprio, CancellationToken ct)
    {
        if (d.ConfirmarHomonimo)
        {
            return;
        }

        var repetidos = await RepeticoesAsync(d.Nome, d.DataDeNascimento, proprio, ct).ConfigureAwait(false);
        if (repetidos.Count > 0)
        {
            var r = repetidos[0];
            throw new RegraVioladaException(
                $"Já há {r.Nome}{(r.DataDeNascimento is { } n ? $", nascido(a) em {n:dd/MM/yyyy}" : string.Empty)}. Confira se não é a mesma pessoa; se for outra, confirme o cadastro.",
                "homonimo");
        }
    }

    private async Task<List<PossivelRepeticao>> RepeticoesAsync(string? nome, DateOnly? nascimento, Guid? ignorar, CancellationToken ct)
    {
        var n = (nome ?? string.Empty).Trim();
        if (n.Length == 0 || nascimento is null)
        {
            return [];
        }

        var termo = n.ToUpper(PtBr);
#pragma warning disable CA1304, CA1311, CA1862 // ToUpper dentro de expressão traduzida para SQL (upper do PostgreSQL).
        return await Dados.ListarAsync(
            from c in Dados.Ler<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Paciente && c.Nome.ToUpper() == termo && (ignorar == null || c.Id != ignorar))
            join f in Dados.Ler<Paciente>() on c.Id equals f.Id
            where f.DataDeNascimento == nascimento
            select new PossivelRepeticao(c.Id, c.Nome, f.DataDeNascimento), ct).ConfigureAwait(false);
#pragma warning restore CA1304, CA1311, CA1862
    }

    /// <summary>Linha da busca com inicialização por membro: o EF continua a consulta (filtro e ordem) sobre ela.</summary>
    private sealed class LinhaDaBusca
    {
        public Guid Id { get; init; }

        public string Nome { get; init; } = string.Empty;

        public string? NomeSocial { get; init; }

        public DateOnly? Nascimento { get; init; }

        public string? Documento { get; init; }

        public string? Telefone { get; init; }

        public bool TemFicha { get; init; }

        public bool PreCadastro { get; init; }

        public DateTimeOffset CriadaEm { get; init; }

        public string? OutroTelefone { get; init; }

        public bool ConsenteWhatsApp { get; init; }
    }
}
