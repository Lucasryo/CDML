using System.Globalization;
using System.Text.RegularExpressions;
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
public sealed partial class ServicoDePacientes(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario,
    BuscaParecida.IBuscaParecidaDePacientes? parecida = null, CDML.Aplicacao.Recursos.IServicoDeRecursos? recursos = null)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDePacientes
{
    public async Task<IReadOnlyList<PacienteNaLista>> BuscarAsync(string? texto, int limite = 50, CancellationToken ct = default)
    {
        // Quem lança no financeiro (vende pacote, lança conta a receber) também acha o paciente: é a mesma contraparte que
        // ele já vê em Contas a receber (B19, v13). A lista completa (ListarAsync) continua da recepção.
        // Quem atende também acha o paciente: o médico emite documento sem atendimento (Documentos › Novo documento; dono, 20/11/2026).
        if (!Usuario.Pode(PermissoesDoFinanceiro.Lancar) && !Usuario.Pode(CDML.Aplicacao.Consultorio.PermissoesDoConsultorio.Atender)) ExigirLeitura(PermissoesDaRecepcao.Ver);
        var (q, temTexto) = ConsultaDaBusca(texto, FiltroDePacientes.Nenhum);
        var ordenada = temTexto ? q.OrderBy(l => l.Nome).ThenBy(l => l.Id) : q.OrderByDescending(l => l.CriadaEm).ThenBy(l => l.Id);
        var cabem = Math.Clamp(limite, 1, 200);
        var linhas = await Dados.ListarAsync(ordenada.Take(cabem), ct).ConfigureAwait(false);
        return await ComParecidosAsync(texto, await NaListaAsync(linhas, ct).ConfigureAwait(false), cabem, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// A lista de Pacientes, filtrada e paginada no banco (docs/decisoes/listas-e-paginacao.md e filtros.md): a busca e o filtro
    /// cortam a consulta; os números contam TUDO o que passa (e não só a página): quantos achou, quantos têm a ficha incompleta e
    /// quantos têm horário marcado; o total é o cadastro ativo sem busca nem filtro ("12 de 33"). O cadastro cresce sem limite:
    /// a tela nunca traz o cadastro inteiro. "Sem celular" segue a regra do WhatsApp (TelefoneCelular), que não vira SQL: o resto
    /// do filtro corta no banco e só os que sobram são lidos para a regra e a página.
    /// </summary>
    public async Task<ListaDePacientes> ListarAsync(PedidoDaListaDePacientes pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        // v102 (dono, 02/12/2026): o médico acha o paciente e abre o histórico fora do atendimento (Consultório › Pacientes).
        if (!Usuario.Pode(CDML.Aplicacao.Consultorio.PermissoesDoConsultorio.Atender)) ExigirLeitura(PermissoesDaRecepcao.Ver);
        var filtro = pedido.Filtro ?? FiltroDePacientes.Nenhum;
        var (q, temTexto) = ConsultaDaBusca(pedido.Texto, filtro);
        var hoje = Hoje;
        var marcados = Dados.Ler<Agendamento>()
            .Where(a => a.Data >= hoje && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado));
        var cadastro = await Dados.ContarAsync(Dados.Ler<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Paciente && c.Ativa), ct).ConfigureAwait(false);
        var tamanho = Math.Clamp(pedido.TamanhoDaPagina, 1, 100);
        // A ordem tem desempate pelo Id: a mesma pessoa não aparece em duas páginas nem some entre elas.
        static IOrderedQueryable<LinhaDaBusca> Ordenar(IQueryable<LinhaDaBusca> x, bool porNome) =>
            porNome ? x.OrderBy(l => l.Nome).ThenBy(l => l.Id) : x.OrderByDescending(l => l.CriadaEm).ThenBy(l => l.Id);

        if (filtro.SemCelular)
        {
            var candidatos = (await Dados.ListarAsync(Ordenar(q, temTexto), ct).ConfigureAwait(false))
                .Where(l => !TelefoneCelular.EhCelular(l.Telefone) && !TelefoneCelular.EhCelular(l.OutroTelefone)).ToList();
            var ids = candidatos.Select(l => l.Id).ToList();
            var comHorarioEmMemoria = ids.Count == 0 ? 0 : (await Dados.ListarAsync(marcados.Where(a => ids.Contains(a.PacienteId)).Select(a => a.PacienteId), ct).ConfigureAwait(false)).Distinct().Count();
            var incompletasEmMemoria = candidatos.Count(Incompleta);
            var daAbaEmMemoria = pedido.SoFichaIncompleta ? candidatos.Where(Incompleta).ToList() : candidatos;
            var numeroEmMemoria = NumeroDaPagina(pedido.Pagina, daAbaEmMemoria.Count, tamanho);
            var itensEmMemoria = await NaListaAsync(daAbaEmMemoria.Skip((numeroEmMemoria - 1) * tamanho).Take(tamanho).ToList(), ct).ConfigureAwait(false);
            return new ListaDePacientes(new Pagina<PacienteNaLista>(itensEmMemoria, daAbaEmMemoria.Count, numeroEmMemoria, tamanho), candidatos.Count, incompletasEmMemoria,
                comHorarioEmMemoria, cadastro);
        }

        var achados = await Dados.ContarAsync(q, ct).ConfigureAwait(false);
        // v113: ninguém com esse nome exato ou trecho: os de nome parecido, marcados (a busca que perdoa erro de digitação).
        if (achados == 0 && temTexto && await SoParecidosAsync(pedido, filtro, tamanho, cadastro, ct).ConfigureAwait(false) is { } parecidos) return parecidos;
        var incompletas = await Dados.ContarAsync(q.Where(l => !l.TemFicha || l.Nascimento == null || l.PreCadastro), ct).ConfigureAwait(false);
        var comHorario = await Dados.ContarAsync(q.Where(l => marcados.Any(a => a.PacienteId == l.Id)), ct).ConfigureAwait(false);
        var daAba = pedido.SoFichaIncompleta ? q.Where(l => !l.TemFicha || l.Nascimento == null || l.PreCadastro) : q;
        var total = pedido.SoFichaIncompleta ? incompletas : achados;
        var numero = NumeroDaPagina(pedido.Pagina, total, tamanho);
        var linhas = await Dados.ListarAsync(Ordenar(daAba, temTexto).Skip((numero - 1) * tamanho).Take(tamanho), ct).ConfigureAwait(false);
        var itens = await NaListaAsync(linhas, ct).ConfigureAwait(false);
        return new ListaDePacientes(new Pagina<PacienteNaLista>(itens, total, numero, tamanho), achados, incompletas, comHorario, cadastro);
    }

    private static bool Incompleta(LinhaDaBusca l) => !l.TemFicha || l.Nascimento is null || l.PreCadastro;

    /// <summary>A página pedida, entre 1 e a última (pedido além do fim cai na última).</summary>
    private static int NumeroDaPagina(int pedida, int total, int tamanho) => Math.Clamp(pedida, 1, Math.Max(1, (total + tamanho - 1) / tamanho));

    /// <summary>A busca de pacientes (nome, nome social, CPF, telefone, nascimento ou carteirinha) com o filtro no banco, sem ordem nem limite.</summary>
    private (IQueryable<LinhaDaBusca> Consulta, bool TemTexto) ConsultaDaBusca(string? texto, FiltroDePacientes filtro)
    {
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
                // O nome acha com ou sem acento ("Joao" acha "João"): ~* no PostgreSQL (BuscaSemAcento, R6).
                var padrao = BuscaSemAcento.Padrao(t);
#pragma warning disable CA1304, CA1311, CA1862 // ToUpper dentro de expressão traduzida para SQL (upper do PostgreSQL).
                q = q.Where(l => Regex.IsMatch(l.Nome, padrao, RegexOptions.IgnoreCase) || (l.NomeSocial != null && Regex.IsMatch(l.NomeSocial, padrao, RegexOptions.IgnoreCase))
                    || carteirinhas.Any(k => k.PacienteId == l.Id && k.Numero.ToUpper().Contains(termo)));
#pragma warning restore CA1304, CA1311, CA1862
            }
        }

        return (q, t.Length > 0);
    }

    /// <summary>As linhas lidas viram a linha da tela: convênios das carteirinhas ativas e o próximo horário marcado.</summary>
    private async Task<IReadOnlyList<PacienteNaLista>> NaListaAsync(List<LinhaDaBusca> linhas, CancellationToken ct)
    {
        if (linhas.Count == 0)
        {
            return [];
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
        return linhas.Select(l => new PacienteNaLista(l.Id, Paciente.NomeParaChamar(l.Nome, l.NomeSocial), l.Nome, l.Nascimento,
                l.Documento is { Length: 11 } cpf ? DocumentoFiscal.Ler(cpf).Formatado : null, l.Telefone,
                convenios[l.Id].Where(n => n is not null).Distinct().ToList() is { Count: > 0 } cs ? string.Join(", ", cs) : null,
                proximos.TryGetValue(l.Id, out var p) ? p : null, !l.TemFicha || l.Nascimento is null || l.PreCadastro))
            .ToList();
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
        // A ficha (o cadastro, sem dinheiro) é da recepção e também de quem atende: o médico abre a ficha completa do
        // paciente a partir do atendimento (pedido do dono, 17/11/2026). A lista e a busca também são de quem atende (v102: Consultório › Pacientes).
        if (!Usuario.Pode(CDML.Aplicacao.Consultorio.PermissoesDoConsultorio.Atender) && !Usuario.Pode(PermissoesDoFinanceiro.Lancar)) ExigirLeitura(PermissoesDaRecepcao.Ver);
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

        PedidoDeMesclaNaFicha? pedido = null;
        if (f is { MesclaPedidaComId: { } dupId, MesclaPedidaEm: { } pedidoEm })
        {
            var dup = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(x => x.Id == dupId).Select(x => x.Nome), ct).ConfigureAwait(false);
            pedido = new PedidoDeMesclaNaFicha(dupId, dup ?? "Cadastro não encontrado", f.MotivoDoPedidoDeMescla ?? string.Empty, pedidoEm, f.MesclaPedidaPorNome ?? string.Empty);
        }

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
            declaracoes, contatos, guias, detalhe, f?.PreCadastro ?? false, mesclados, pedido);
    }

    public async Task<IReadOnlyList<PossivelRepeticao>> PossiveisRepeticoesAsync(string? nome, DateOnly? nascimento, Guid? ignorar = null, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var repetidos = await RepeticoesAsync(nome, nascimento, ignorar, ct).ConfigureAwait(false);
        return repetidos.Count > 0 || nome is null || nascimento is null ? repetidos : await RepeticoesParecidasAsync(nome, nascimento.Value, ignorar, ct).ConfigureAwait(false);
    }

    public Task<Resultado<Guid>> CadastrarAsync(DadosDoPaciente dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.CadastrarPaciente, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            await ConferirTudoAsync(dados, null, ct).ConfigureAwait(false);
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

    /// <summary>
    /// O pré-cadastro rápido (nome, nascimento, telefone): o balcão, e também quem atende, para o documento sem atendimento de um
    /// paciente que ainda não tem ficha (dono, 20/11/2026). O cadastro completo e a alteração da ficha continuam só do balcão.
    /// </summary>
    public Task<Resultado<Guid>> PreCadastrarAsync(DadosDoPreCadastro dados, CancellationToken ct = default) =>
        ExecutarAsync(Usuario.Pode(PermissoesDaRecepcao.CadastrarPaciente) || !Usuario.Pode(CDML.Aplicacao.Consultorio.PermissoesDoConsultorio.Atender)
            ? PermissoesDaRecepcao.CadastrarPaciente : CDML.Aplicacao.Consultorio.PermissoesDoConsultorio.Atender, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            // Todos os campos de uma vez (lição 3): o balcão corrige nome, nascimento, telefone e CPF num clique só.
            var erros = new List<ErroDeCampo>();
            if (string.IsNullOrWhiteSpace(dados.Nome))
            {
                erros.Add(new ErroDeCampo("nome", "Informe o nome completo, como no documento."));
            }

            if (dados.DataDeNascimento is not { } nascimento)
            {
                erros.Add(new ErroDeCampo("dataDeNascimento", "Informe a data de nascimento: ela separa homônimos e dá a prioridade pela idade."));
            }
            else if (nascimento > Hoje)
            {
                erros.Add(new ErroDeCampo("dataDeNascimento", "A data de nascimento não pode ser depois de hoje: confira o ano."));
            }

            if (string.IsNullOrWhiteSpace(dados.Telefone))
            {
                erros.Add(new ErroDeCampo("telefone", "Informe um telefone para contato (do responsável, se for criança)."));
            }
            else
            {
                try { Paciente.Telefone(dados.Telefone, "telefone"); }
                catch (RegraVioladaException e) { erros.Add(new ErroDeCampo(e.Campo ?? "telefone", e.Message)); }
            }

            string? cpf = null;
            if (!string.IsNullOrWhiteSpace(dados.Cpf))
            {
                try { cpf = await ConferirCpfAsync(dados.Cpf, null, ct).ConfigureAwait(false); }
                catch (RegraVioladaException e) when (e is not RegrasVioladasException) { erros.Add(new ErroDeCampo(e.Campo ?? "cpf", e.Message)); }
            }

            if (erros.Count > 0)
            {
                throw new RegrasVioladasException(erros);
            }

            var completo = new DadosDoPaciente(dados.Nome!.Trim(), null, dados.DataDeNascimento, cpf, SexoDoPaciente.NaoInformado, dados.Telefone, null, null, null,
                false, false, false, null, dados.ResponsavelNome, null, null, null, null, dados.ConfirmarHomonimo);
            await ConferirHomonimoAsync(completo, null, ct).ConfigureAwait(false);
            var contraparte = Contraparte.Criar(TipoDeContraparte.Paciente, completo.Nome, cpf, Agora);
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
            await ConferirTudoAsync(dados, pacienteId, ct).ConfigureAwait(false);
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
        // Lê quem vê a recepção ou quem configura as especialidades e os exames.
        // v102: e quem atende (o filtro de convênio de Consultório › Pacientes).
        if (!Usuario.Pode(Cadastros.Especialidades.PermissoesDasEspecialidades.Configurar) && !Usuario.Pode(CDML.Aplicacao.Consultorio.PermissoesDoConsultorio.Atender))
            ExigirLeitura(PermissoesDaRecepcao.Ver);
        var lista = await Dados.ListarAsync(
            from cv in Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Situacao == SituacaoDoConvenio.Ativo)
            join p in Dados.Ler<Contraparte>() on cv.ContraparteId equals p.Id
            select new ConvenioDaRecepcao(cv.Id, p.Nome, cv.EhOperadoraAns), ct).ConfigureAwait(false);
        return lista.OrderBy(c => c.Nome, StringComparer.Create(PtBr, true)).ToList();
    }

    public async Task<Guid?> ConvenioDaUltimaVezAsync(Guid pacienteId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        // A última vez em que o paciente VEIO (chegou, em atendimento ou atendido); marcado, falta e cancelado não contam.
        var ultimo = (await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.PacienteId == pacienteId
                    && (a.Situacao == SituacaoDoAgendamento.Chegou || a.Situacao == SituacaoDoAgendamento.EmAtendimento || a.Situacao == SituacaoDoAgendamento.Atendido))
                .OrderByDescending(a => a.Data).ThenByDescending(a => a.Inicio).Select(a => new { a.ConvenioId, a.TabelaDoConvenioId }).Take(1), ct).ConfigureAwait(false))
            .FirstOrDefault();
        if ((ultimo?.ConvenioId ?? ultimo?.TabelaDoConvenioId) is not { } id) return null;
        return await Dados.ExisteAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Id == id && c.Situacao == SituacaoDoConvenio.Ativo), ct).ConfigureAwait(false) ? id : null;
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

    /// <summary>
    /// Confere o formulário inteiro antes de gravar e recusa com TODOS os campos errados de uma vez (B8 da v13): nome, CPF,
    /// e-mail, telefone e a ficha. Só lê; quem grava continua sendo o caminho de sempre, que repete as mesmas regras.
    /// </summary>
    private async Task ConferirTudoAsync(DadosDoPaciente d, Guid? proprio, CancellationToken ct)
    {
        var erros = new List<ErroDeCampo>();
        void Tentar(Action conferir)
        {
            try
            {
                conferir();
            }
            catch (RegrasVioladasException e) when (e.Erros.Count > 0)
            {
                erros.AddRange(e.Erros);
            }
            catch (RegraVioladaException e)
            {
                erros.Add(new ErroDeCampo(e.Campo ?? string.Empty, e.Message));
            }
        }

        if (string.IsNullOrWhiteSpace(d.Nome))
        {
            erros.Add(new ErroDeCampo("nome", "Informe o nome completo, como no documento."));
        }
        else
        {
            Tentar(() => Contraparte.Criar(TipoDeContraparte.Paciente, d.Nome, null, Agora));
        }
        try
        {
            await ConferirCpfAsync(d.Cpf, proprio, ct).ConfigureAwait(false);
        }
        catch (RegraVioladaException e)
        {
            erros.Add(new ErroDeCampo(e.Campo ?? "cpf", e.Message));
        }

        var rascunho = Contraparte.Criar(TipoDeContraparte.Paciente, "Conferência", null, Agora);
        Tentar(() => rascunho.DefinirContato(d.Email, null, null));
        Tentar(() => rascunho.DefinirContato(null, d.Telefone, null));
        Tentar(() => rascunho.DefinirContato(null, null, d.Endereco));
        erros.AddRange(Paciente.ErrosDaFicha(Ficha(d), Hoje));
        // Nome recusado para aqui, mesmo sozinho: sem nome não há homônimo a procurar (D036, dossiê 6: a tela manda o nome
        // vazio para o serviço conferir o resto junto).
        if (erros.Count > 1)
        {
            throw new RegrasVioladasException(erros);
        }

        if (erros is [{ Campo: "nome" } soNome])
        {
            throw new RegraVioladaException(soNome.Frase, "nome");
        }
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
        if (repetidos.Count == 0 && d.Nome is { } nome && d.DataDeNascimento is { } nascimento) repetidos = await RepeticoesParecidasAsync(nome, nascimento, proprio, ct).ConfigureAwait(false);
        if (repetidos.Count > 0)
        {
            var r = repetidos[0];
            throw new RegraVioladaException(
                $"Já há {r.Nome}{(r.DataDeNascimento is { } n ? $", com nascimento em {n:dd/MM/yyyy}" : string.Empty)}. Confira se não é a mesma pessoa; se for outra, confirme o cadastro.",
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
