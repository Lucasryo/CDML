using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// A agenda de verdade: os tipos de atendimento, o registro de contato, a série e a lista de espera. A marcação passa pelo
/// mesmo <see cref="MarcarSemSalvarAsync"/> do agendamento avulso (as mesmas regras da agenda) e cada ato grava inteiro, com
/// a trilha, num salvamento só.
/// </summary>
public sealed partial class ServicoDaAgenda : IServicoDaMarcacao
{
    // ───────────── Tipos de atendimento ─────────────

    public Task<Resultado<Guid>> CriarTipoAsync(DadosDoTipoDeAtendimento dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasEspecialidades.Configurar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            await ConferirNomeDoTipoAsync(dados.Nome, null, ct).ConfigureAwait(false);
            var especialidade = await EscolhaDeEspecialidade.ConferirAsync(Dados, dados.Especialidade, null, ct).ConfigureAwait(false);
            var convenios = await ConferirConveniosParceirosAsync(dados, [], ct).ConfigureAwait(false);
            var t = TipoDeAtendimentoDaAgenda.Criar(dados.Nome, dados.Natureza, DuracaoInformada(dados), especialidade, dados.CodigoDoProcedimento,
                dados.InstrucoesDePreparo, Autor, Agora, dados.Local, convenios);
            if (dados.Mapa is { } m) t.DefinirNoMapa(m.Regiao, m.Medida, m.Unidade, m.Referencia, m.ReferenciaEhMinima, Autor, Agora);
            Dados.Adicionar(t);
            Auditar("agenda.tipo-criado", nameof(TipoDeAtendimentoDaAgenda), t.Id, $"Tipo de atendimento {t.Nome}: {await DescreverOndeAsync(t, ct).ConfigureAwait(false)}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return t.Id;
        }, ct);

    public Task<Resultado> AlterarTipoAsync(Guid tipoId, DadosDoTipoDeAtendimento dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasEspecialidades.Configurar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var t = await ObterAsync(Dados.Consultar<TipoDeAtendimentoDaAgenda>().Where(x => x.Id == tipoId), "Tipo de atendimento não encontrado: recarregue a tela.", null, ct)
                .ConfigureAwait(false);
            await ConferirNomeDoTipoAsync(dados.Nome, tipoId, ct).ConfigureAwait(false);
            var antes = $"{t.Nome}, {await DescreverOndeAsync(t, ct).ConfigureAwait(false)}";
            var especialidade = await EscolhaDeEspecialidade.ConferirAsync(Dados, dados.Especialidade, t.Especialidade, ct).ConfigureAwait(false);
            var convenios = await ConferirConveniosParceirosAsync(dados, t.ConveniosParceiros, ct).ConfigureAwait(false);
            t.Alterar(dados.Nome, dados.Natureza, DuracaoInformada(dados), especialidade, dados.CodigoDoProcedimento, dados.InstrucoesDePreparo, Autor, Agora,
                dados.Local, convenios);
            // Mapa do corpo (fase 2): o exame liga a uma região do corpo pelo cadastro; nulo mantém o que estava.
            if (dados.Mapa is { } m) t.DefinirNoMapa(m.Regiao, m.Medida, m.Unidade, m.Referencia, m.ReferenciaEhMinima, Autor, Agora);
            Auditar("agenda.tipo-alterado", nameof(TipoDeAtendimentoDaAgenda), t.Id, $"Tipo de atendimento: de {antes} para {t.Nome}, {await DescreverOndeAsync(t, ct).ConfigureAwait(false)}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> AtivarTipoAsync(Guid tipoId, bool ativo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasEspecialidades.Configurar, async () =>
        {
            var t = await ObterAsync(Dados.Consultar<TipoDeAtendimentoDaAgenda>().Where(x => x.Id == tipoId), "Tipo de atendimento não encontrado: recarregue a tela.", null, ct)
                .ConfigureAwait(false);
            if (ativo)
            {
                await ConferirNomeDoTipoAsync(t.Nome, tipoId, ct).ConfigureAwait(false);
                t.Reativar(Autor, Agora);
            }
            else
            {
                t.Desativar(Autor, Agora);
            }

            Auditar(ativo ? "agenda.tipo-reativado" : "agenda.tipo-desativado", nameof(TipoDeAtendimentoDaAgenda), t.Id, $"Tipo de atendimento {t.Nome} {(ativo ? "reativado" : "desativado")}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    /// <summary>A duração do formulário. Em parceria não se usa (não ocupa a grade): sem ela, guarda-se o padrão.</summary>
    private static int DuracaoInformada(DadosDoTipoDeAtendimento dados) =>
        dados.DuracaoEmMinutos ?? (dados.Local == LocalDoAtendimento.EmParceria
            ? TipoDeAtendimentoDaAgenda.DuracaoDaParceria
            : throw new RegraVioladaException("Informe a duração em minutos (por exemplo, 30).", "duracao"));

    private async Task<string> DescreverOndeAsync(TipoDeAtendimentoDaAgenda t, CancellationToken ct)
    {
        if (!t.EmParceria)
        {
            return $"{t.DuracaoEmMinutos} min";
        }

        var nomes = await NomesDosConveniosAsync(t.ConveniosParceiros, ct).ConfigureAwait(false);
        return nomes.Count == 0 ? "em parceria, sem convênio ligado" : $"em parceria ({string.Join(", ", nomes)})";
    }

    /// <summary>
    /// Os convênios parceiros do formulário: só no exame em parceria; cada um tem de estar no cadastro do faturamento, e o que entra
    /// agora tem de estar ativo (o que já estava ligado e foi pausado depois continua, para a gerência ver e tirar).
    /// </summary>
    private async Task<IReadOnlyList<Guid>> ConferirConveniosParceirosAsync(DadosDoTipoDeAtendimento dados, IReadOnlyCollection<Guid> jaLigados, CancellationToken ct)
    {
        if (dados.Local != LocalDoAtendimento.EmParceria || dados.Convenios is not { Count: > 0 } pedidos)
        {
            return [];
        }

        var ids = pedidos.Where(c => c != Guid.Empty).Distinct().ToList();
        var cadastro = await Dados.ListarAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => ids.Contains(c.Id)).Select(c => new { c.Id, c.Situacao }), ct).ConfigureAwait(false);
        if (cadastro.Count != ids.Count)
        {
            throw new RegraVioladaException("Um dos convênios escolhidos não está no cadastro do faturamento: recarregue a tela.", "convenios");
        }

        if (cadastro.Any(c => c.Situacao != SituacaoDoConvenio.Ativo && !jaLigados.Contains(c.Id)))
        {
            throw new RegraVioladaException("Só um convênio ativo entra como parceiro: o escolhido está pausado ou encerrado.", "convenios");
        }

        return ids;
    }

    private async Task<List<string>> NomesDosConveniosAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var nomes = await Dados.ListarAsync(
            from cv in Dados.Ler<ConvenioDeFaturamento>().Where(c => ids.Contains(c.Id))
            join p in Dados.Ler<Contraparte>() on cv.ContraparteId equals p.Id
            select new { cv.Id, p.Nome }, ct).ConfigureAwait(false);
        return ids.Select(i => nomes.FirstOrDefault(n => n.Id == i)?.Nome).OfType<string>().ToList();
    }

    private async Task ConferirNomeDoTipoAsync(string? nome, Guid? exceto, CancellationToken ct)
    {
        var n = (nome ?? string.Empty).Trim();
        if (n.Length == 0)
        {
            return;
        }

        var ativos = await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Ativo && t.Id != exceto).Select(t => t.Nome), ct).ConfigureAwait(false);
        if (ativos.Any(a => string.Equals(a.Trim(), n, StringComparison.OrdinalIgnoreCase)))
        {
            throw new RegraVioladaException("Já há um tipo de atendimento ativo com este nome.", "nome");
        }
    }

    // ───────────── Contato ─────────────

    public Task<Resultado<Guid>> RegistrarContatoAsync(Guid agendamentoId, MeioDoContato meio, ResultadoDoContato resultado, string? observacao, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var a = await AgendamentoAsync(agendamentoId, ct).ConfigureAwait(false);
            var contato = ContatoDoAgendamento.Registrar(a, meio, resultado, observacao, Autor, Agora);
            Dados.Adicionar(contato);
            var confirmou = resultado == ResultadoDoContato.Confirmou && a.Situacao == SituacaoDoAgendamento.Agendado;
            if (confirmou)
            {
                a.Confirmar(Autor, Agora);
            }

            Auditar("agenda.contato", nameof(Agendamento), a.Id,
                $"Contato ({ContatoDoAgendamento.Rotulo(meio)}): {ContatoDoAgendamento.Rotulo(resultado)}{(confirmou ? "; presença confirmada" : string.Empty)}", contato.Observacao);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return contato.Id;
        }, ct);

    // ───────────── Série ─────────────

    public Task<Resultado<IReadOnlyList<SessaoPrevista>>> PreverSerieAsync(DadosDaSerie dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Ver, async () => (IReadOnlyList<SessaoPrevista>)await PreverAsync(dados, ct).ConfigureAwait(false), ct);

    public Task<Resultado<SerieMarcada>> MarcarSerieAsync(DadosDaSerie dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var sessoes = await PreverAsync(dados, ct).ConfigureAwait(false);
            var p = dados.Primeira;
            var serie = SerieDeAgendamentos.Criar(p.PacienteId, p.ProfissionalId, p.TipoDeAtendimentoId, sessoes[0].Data, p.Inicio, dados.Dias, dados.ACadaSemanas,
                dados.Quantidade, sessoes.Count(s => s.Cabe), Autor, Agora);
            Dados.Adicionar(serie);
            Agendamento? primeira = null;
            foreach (var s in sessoes.Where(s => s.Cabe))
            {
                var a = await MarcarSemSalvarAsync(p with { Data = s.Data, Encaixe = false }, serie.Id, ct).ConfigureAwait(false);
                primeira ??= a;
            }

            var fora = sessoes.Where(s => !s.Cabe).ToList();
            Auditar("agenda.serie", nameof(SerieDeAgendamentos), serie.Id,
                $"Série de {serie.QuantidadeMarcada} de {serie.QuantidadePedida} sessões a partir de {serie.PrimeiraData:dd/MM/yyyy} às {serie.Inicio:HH\\:mm}"
                + (fora.Count == 0 ? string.Empty : $"; de fora: {string.Join(", ", fora.Select(f => f.Data.ToString("dd/MM", PtBr)))}"));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return new SerieMarcada(serie.Id, sessoes, await AvisosAsync(primeira!.PacienteId, primeira.ConvenioId, primeira.Data, ct).ConfigureAwait(false));
        }, ct);

    public Task<Resultado<int>> CancelarSerieAsync(Guid serieId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var serie = await ObterAsync(Dados.Consultar<SerieDeAgendamentos>().Where(s => s.Id == serieId), "Série não encontrada: recarregue a agenda.", null, ct).ConfigureAwait(false);
            var hoje = Hoje;
            var agora = TimeOnly.FromDateTime(AgoraNaClinica);
            var abertas = (await Dados.ListarAsync(Dados.Consultar<Agendamento>().Where(a => a.SerieId == serieId && a.Data >= hoje
                    && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado)), ct).ConfigureAwait(false))
                .Where(a => a.Data > hoje || a.Inicio >= agora).ToList();
            if (abertas.Count == 0)
            {
                throw new RegraVioladaException("Não há sessão por acontecer nesta série: nada a cancelar.", "serie");
            }

            foreach (var a in abertas)
            {
                a.Cancelar(motivo ?? string.Empty, Autor, Agora);
                await FecharPedidosDoHorarioAsync(a, DesfechoDoPedido.HorarioCancelado, ct).ConfigureAwait(false);
                await AlinharContaDoAtendimentoAsync(a, ct).ConfigureAwait(false);
            }

            serie.Cancelar(abertas[0].MotivoDoCancelamento!, Autor, Agora);
            Auditar("agenda.serie-cancelada", nameof(SerieDeAgendamentos), serie.Id,
                $"Série cancelada: {abertas.Count} sessão(ões) a partir de {abertas.Min(a => a.Data):dd/MM/yyyy}", serie.MotivoDoCancelamento);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return abertas.Count;
        }, ct);

    /// <summary>Cada sessão da série e se cabe (a mesma regra do agendamento avulso, sem encaixe).</summary>
    private async Task<List<SessaoPrevista>> PreverAsync(DadosDaSerie dados, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(dados.Primeira);
        var p = dados.Primeira;
        if (p.PacienteId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha o paciente (busque pelo nome, CPF ou telefone).", "paciente");
        }

        await ProfissionalAtivoAsync(p.ProfissionalId, ct).ConfigureAwait(false);
        var datas = RegrasDaSerie.Datas(p.Data, dados.Dias ?? [], dados.ACadaSemanas, dados.Quantidade);
        var agenda = await AgendaAsync(p.ProfissionalId, ct).ConfigureAwait(false);
        int? duracaoDoTipo = null;
        if (p.TipoDeAtendimentoId is { } tipoId)
        {
            var tipo = await Dados.PrimeiroAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Id == tipoId && t.Ativo), ct)
                .ConfigureAwait(false) ?? throw new RegraVioladaException("Tipo de atendimento não encontrado ou desativado: escolha outro.", "tipo");
            if (tipo.EmParceria)
            {
                throw new RegraVioladaException(RegrasDaParceria.FraseDaGrade(tipo.Nome), "tipo");
            }

            duracaoDoTipo = tipo.DuracaoEmMinutos;
        }

        var duracao = p.DuracaoEmMinutos ?? duracaoDoTipo ?? agenda?.DuracaoEmMinutos ?? 30;
        var de = datas[0];
        var ate = datas[^1];
        var marcados = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.ProfissionalId == p.ProfissionalId && a.Data >= de && a.Data <= ate), ct).ConfigureAwait(false);
        var bloqueios = await BloqueiosAtivosAsync(de, ate, ct).ConfigureAwait(false);
        var lista = new List<SessaoPrevista>();
        for (var i = 0; i < datas.Count; i++)
        {
            var data = datas[i];
            string? motivo = null;
            try
            {
                RegrasDaAgenda.Conferir(new HorarioPedido(p.ProfissionalId, data, p.Inicio, duracao, false), agenda, marcados.Where(a => a.Data == data), bloqueios,
                    Feriado(data), AgoraNaClinica);
            }
            catch (RegraVioladaException e)
            {
                motivo = e.Message;
            }

            lista.Add(new SessaoPrevista(i + 1, data, p.Inicio, motivo is null, motivo));
        }

        return lista;
    }

    // ───────────── Lista de espera ─────────────

    public Task<Resultado<Guid>> IncluirNaEsperaAsync(DadosDaEspera dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ListaDeEspera, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var paciente = await ObterAsync(Dados.Ler<Contraparte>().Where(c => c.Id == dados.PacienteId && c.Tipo == TipoDeContraparte.Paciente && c.Ativa),
                "Escolha o paciente (busque pelo nome, CPF ou telefone).", "paciente", ct).ConfigureAwait(false);
            string? profissional = null;
            if (dados.ProfissionalId is { } pid)
            {
                profissional = await ProfissionalAtivoAsync(pid, ct).ConfigureAwait(false);
            }

            if (dados.TipoDeAtendimentoId is { } tid)
            {
                var tipo = await Dados.PrimeiroAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Id == tid && t.Ativo), ct).ConfigureAwait(false)
                    ?? throw new RegraVioladaException("Tipo de atendimento não encontrado ou desativado: escolha outro.", "tipo");
                if (tipo.EmParceria)
                {
                    throw new RegraVioladaException(RegrasDaParceria.FraseDaGrade(tipo.Nome), "tipo");
                }
            }

            // A especialidade da espera vem do cadastro (só quando não há profissional escolhido: aí vale a dele).
            var especialidade = dados.ProfissionalId is null
                ? await EscolhaDeEspecialidade.ConferirAsync(Dados, dados.Especialidade, null, ct).ConfigureAwait(false)
                : null;

            if (dados.ConvenioId is { } cid && !await Dados.ExisteAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Id == cid && c.Situacao == SituacaoDoConvenio.Ativo), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("Este convênio não está atendendo (pausado ou encerrado): escolha particular ou outro convênio.", "convenio");
            }

            var pedido = PedidoDeEspera.Incluir(dados.PacienteId, dados.ProfissionalId, especialidade, dados.TipoDeAtendimentoId, dados.Periodos, dados.Dias,
                dados.ConvenioId, dados.Prioridade, dados.Observacao, Autor, Agora);
            var repetido = await Dados.ExisteAsync(Dados.Ler<PedidoDeEspera>().Where(e => e.PacienteId == pedido.PacienteId && e.Situacao == SituacaoDaEspera.Aguardando
                && e.ProfissionalId == pedido.ProfissionalId && e.Especialidade == pedido.Especialidade), ct).ConfigureAwait(false);
            if (repetido)
            {
                throw new RegraVioladaException($"{paciente.Nome} já está na lista de espera para {profissional ?? pedido.Especialidade}.", "paciente");
            }

            Dados.Adicionar(pedido);
            Auditar("espera.incluido", nameof(PedidoDeEspera), pedido.Id,
                $"{paciente.Nome} na lista de espera de {profissional ?? pedido.Especialidade} (prioridade {RegrasDaListaDeEspera.Rotulo(pedido.Prioridade).ToLowerInvariant()})");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return pedido.Id;
        }, ct);

    public Task<Resultado> RetirarDaEsperaAsync(Guid esperaId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ListaDeEspera, async () =>
        {
            var pedido = await PedidoAsync(esperaId, ct).ConfigureAwait(false);
            pedido.Retirar(motivo, Autor, Agora);
            Auditar("espera.retirado", nameof(PedidoDeEspera), pedido.Id, "Saiu da lista de espera sem horário", pedido.MotivoDaSaida);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<AgendamentoMarcado>> AgendarDaEsperaAsync(Guid esperaId, VagaPedida vaga, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ListaDeEspera, async () =>
        {
            ArgumentNullException.ThrowIfNull(vaga);
            Exigir(PermissoesDaRecepcao.Agendar);
            var pedido = await PedidoAsync(esperaId, ct).ConfigureAwait(false);
            ConferirNaLista(pedido);

            var a = await MarcarSemSalvarAsync(new DadosDoAgendamento(pedido.PacienteId, vaga.ProfissionalId, vaga.Data, vaga.Inicio, TipoDeAgendamento.Consulta,
                pedido.ConvenioId, TipoDeAtendimentoId: pedido.TipoDeAtendimentoId), null, ct).ConfigureAwait(false);
            pedido.Agendar(a.Id, Autor, Agora);
            Dados.Adicionar(OfertaDeVaga.Registrar(pedido, vaga.ProfissionalId, vaga.Data, vaga.Inicio, ResultadoDaOferta.Aceitou, null, Autor, Agora));
            Auditar("espera.agendado", nameof(PedidoDeEspera), pedido.Id, $"Saiu da lista de espera com horário em {vaga.Data:dd/MM/yyyy} às {vaga.Inicio:HH\\:mm}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return new AgendamentoMarcado(a.Id, await AvisosAsync(a.PacienteId, a.ConvenioId, a.Data, ct).ConfigureAwait(false));
        }, ct);

    public Task<Resultado> RegistrarRecusaAsync(Guid esperaId, VagaPedida vaga, string? observacao, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ListaDeEspera, async () =>
        {
            ArgumentNullException.ThrowIfNull(vaga);
            var pedido = await PedidoAsync(esperaId, ct).ConfigureAwait(false);
            pedido.RegistrarRecusa();
            var oferta = OfertaDeVaga.Registrar(pedido, vaga.ProfissionalId, vaga.Data, vaga.Inicio, ResultadoDaOferta.Recusou, observacao, Autor, Agora);
            Dados.Adicionar(oferta);
            Auditar("espera.recusou", nameof(PedidoDeEspera), pedido.Id, $"Recusou a vaga de {vaga.Data:dd/MM/yyyy} às {vaga.Inicio:HH\\:mm}; continua na lista", oferta.Observacao);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<RespostaDoAvisoDeVaga>> AvisarVagaAsync(Guid esperaId, VagaPedida vaga, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ListaDeEspera, async () =>
        {
            ArgumentNullException.ThrowIfNull(vaga);
            if (!await _avisoDeVaga.LigadoAsync(ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("O aviso por mensagem não está ligado nesta clínica: ofereça a vaga por telefone.", "aviso");
            }

            var pedido = await PedidoAsync(esperaId, ct).ConfigureAwait(false);
            ConferirNaLista(pedido);

            var paciente = await ObterAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pedido.PacienteId).Select(c => new { c.Nome, c.Telefone }), "Paciente não encontrado.", null, ct)
                .ConfigureAwait(false);
            var profissional = await ProfissionalAtivoAsync(vaga.ProfissionalId, ct).ConfigureAwait(false);
            RespostaDoAvisoDeVaga resposta;
            try
            {
                resposta = await _avisoDeVaga.AvisarAsync(new AvisoDeVaga(pedido.PacienteId, paciente.Nome, paciente.Telefone, vaga.ProfissionalId, profissional, vaga.Data, vaga.Inicio, pedido.Id), ct)
                    .ConfigureAwait(false);
            }
#pragma warning disable CA1031 // falha do envio é "não sei", nunca "recusado" (DX 8); o registro guarda e ninguém reenvia sozinho
            catch (Exception ex) when (ex is not RegraVioladaException) // a regra (desligado na clínica, já oferecido) volta à tela com a frase, sem registro
            {
                resposta = RespostaDoAvisoDeVaga.NaoSei;
            }
#pragma warning restore CA1031

            var resultado = resposta switch
            {
                RespostaDoAvisoDeVaga.Enviado => ResultadoDaOferta.AvisoEnviado,
                RespostaDoAvisoDeVaga.Recusado => ResultadoDaOferta.AvisoRecusado,
                _ => ResultadoDaOferta.AvisoIncerto,
            };
            Dados.Adicionar(OfertaDeVaga.Registrar(pedido, vaga.ProfissionalId, vaga.Data, vaga.Inicio, resultado, null, Autor, Agora));
            Auditar("espera.aviso", nameof(PedidoDeEspera), pedido.Id, $"Aviso da vaga de {vaga.Data:dd/MM/yyyy} às {vaga.Inicio:HH\\:mm}: {OfertaDeVaga.Rotulo(resultado)}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return resposta;
        }, ct);

    private static void ConferirNaLista(PedidoDeEspera pedido)
    {
        if (!pedido.Aguardando)
        {
            throw new RegraVioladaException(pedido.Situacao == SituacaoDaEspera.Agendado
                ? "Este paciente já saiu da lista com um horário marcado."
                : "Este pedido já saiu da lista de espera.", "espera");
        }
    }

    private Task<PedidoDeEspera> PedidoAsync(Guid id, CancellationToken ct) =>
        ObterAsync(Dados.Consultar<PedidoDeEspera>().Where(e => e.Id == id), "Pedido da lista de espera não encontrado: recarregue a lista.", null, ct);
}

/// <summary>A porta do aviso de vaga desligada (o padrão): não envia nada, e a tela não oferece o botão.</summary>
public sealed class AvisoDeVagaDesligado : IAvisoDeVagaAoPaciente
{
    public Task<bool> LigadoAsync(CancellationToken ct = default) => Task.FromResult(false);

    public Task<RespostaDoAvisoDeVaga> AvisarAsync(AvisoDeVaga aviso, CancellationToken ct = default) =>
        throw new InvalidOperationException("O aviso de vaga está desligado: quem chama confere Ligado antes.");
}
