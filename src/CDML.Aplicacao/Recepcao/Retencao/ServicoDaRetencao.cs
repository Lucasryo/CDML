using System.Globalization;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Aplicacao.Cadastros.Especialidades;

namespace CDML.Aplicacao.Recepcao.Retencao;

/// <summary>
/// A retenção de pacientes (docs/decisoes/retencao.md). Lê a agenda, a ficha e os convites, e pergunta a <see cref="RegrasDaRetencao"/>
/// quem cai em cada regra; convida pelo WhatsApp oficial pela mesma entrega da confirmação (<see cref="EntregaDoWhatsApp"/>:
/// grava antes, chama a Meta uma vez, grava a resposta e a trilha juntas). Nada sai sozinho: todo convite é um clique de alguém
/// com permissão, e o envio só acontece com o WhatsApp ligado no servidor e os convites ligados pela direção.
/// </summary>
public sealed class ServicoDaRetencao(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario, IEnvioDeWhatsApp envio)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDaRetencao
{
    public async Task<PainelDaRetencao> PainelAsync(Guid? regraId, FiltroDaRetencao? filtro = null, CancellationToken ct = default)
    {
        filtro ??= FiltroDaRetencao.Nenhum;
        ExigirLeitura(PermissoesDaRetencao.Trabalhar);
        var regras = await Dados.ListarAsync(Dados.Ler<RegraDeRetencao>(), ct).ConfigureAwait(false);
        var b = await LerBaseAsync(null, Hoje.AddDays(-RegraDeRetencao.JanelaMaxima - RegraDeRetencao.IntervaloMaximo), ct).ConfigureAwait(false);
        var hoje = Hoje;
        var avaliadas = regras.ToDictionary(r => r.Id, r => r.Vigente(hoje) ? Avaliar(r, b) : []);
        var nomes = await NomesAsync(ct).ConfigureAwait(false);
        var naTela = regras
            .OrderByDescending(r => r.Vigente(hoje)).ThenByDescending(r => r.Ativa).ThenBy(r => r.Nome, StringComparer.Create(PtBr, true))
            .Select(r =>
            {
                var lista = avaliadas[r.Id];
                return NaTela(r, nomes, lista.Count(a => a.Avaliacao.Cai), lista.Count(a => a.Avaliacao.Cai && a.Avaliacao.Estado == EstadoNaRetencao.ParaConvidar));
            })
            .ToList();
        // Sem regra pedida, abre a que mais pede ação: quem quer agendar, depois quem está para convidar.
        var escolhida = regras.FirstOrDefault(r => r.Id == regraId) ?? regras.Where(r => r.Vigente(hoje))
            .OrderByDescending(r => avaliadas[r.Id].Count(a => a.Avaliacao.Cai && a.Avaliacao.Estado == EstadoNaRetencao.QuerAgendar))
            .ThenByDescending(r => avaliadas[r.Id].Count(a => a.Avaliacao.Cai && a.Avaliacao.Estado == EstadoNaRetencao.ParaConvidar))
            .ThenBy(r => r.Nome, StringComparer.Create(PtBr, true)).FirstOrDefault();
        var pacientes = new List<PacienteDaRetencaoNaTela>();
        var fora = new List<ForaDaLista>();
        var naRegra = 0;
        var paraConvidar = 0;
        List<ProfissionalNaRetencao> profissionais = [];
        if (escolhida is not null)
        {
            var lista = avaliadas[escolhida.Id];
            var todos = lista.Where(a => a.Avaliacao.Cai).Select(a => NaTela(escolhida, a, b, nomes)).OrderBy(p => Ordem(p.Estado)).ThenByDescending(p => p.DiasSem)
                .ThenBy(p => p.Paciente, StringComparer.Create(PtBr, true)).ThenBy(p => p.PacienteId).ToList();
            naRegra = todos.Count;
            paraConvidar = todos.Count(p => p.Estado == EstadoNaRetencao.ParaConvidar);
            profissionais = todos.GroupBy(p => p.UltimoProfissionalId).Select(g => new ProfissionalNaRetencao(g.Key, g.First().UltimoCom, g.First().UltimaEspecialidade))
                .OrderBy(p => p.Nome, StringComparer.Create(PtBr, true)).ToList();
            pacientes = todos.Where((filtro with { DiasDaRegra = escolhida.Dias }).Aceita).ToList();
            fora = lista.Where(a => a.Avaliacao.Fora is not null).GroupBy(a => a.Avaliacao.Fora!.Value).OrderBy(g => g.Key)
                .Select(g => new ForaDaLista(g.Key, g.Count())).ToList();
        }

        var querem = avaliadas.Values.SelectMany(l => l).Where(a => a.Avaliacao.Cai && a.Avaliacao.Estado == EstadoNaRetencao.QuerAgendar).Select(a => a.Paciente.PacienteId)
            .Distinct().Count();
        return new PainelDaRetencao(naTela, escolhida?.Id, pacientes, fora, await EnvioAsync(ct).ConfigureAwait(false), querem, naRegra, paraConvidar, profissionais);
    }

    public async Task<ResultadoDaRetencao> ResultadoAsync(DateOnly desde, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRetencao.Trabalhar);
        var inicio = new DateTimeOffset(desde.ToDateTime(TimeOnly.MinValue), Agora.Offset);
        var regras = await Dados.ListarAsync(Dados.Ler<RegraDeRetencao>(), ct).ConfigureAwait(false);
        var convites = await Dados.ListarAsync(Dados.Ler<ConviteDeRetencao>().Where(c => c.Em >= inicio), ct).ConfigureAwait(false);
        var mensagens = await SituacoesAsync(convites, ct).ConfigureAwait(false);
        var pacientes = convites.Select(c => c.PacienteId).Distinct().ToList();
        var visitas = (await VisitasAsync(Dados.Ler<Agendamento>().Where(a => pacientes.Contains(a.PacienteId) && a.CriadoEm >= inicio), ct).ConfigureAwait(false))
            .ToLookup(v => v.PacienteId, v => v.Visita);
        var config = await ConfiguracaoAsync(paraAlterar: false, ct).ConfigureAwait(false);
        var resultado = regras
            .Select(r =>
            {
                var daRegra = convites.Where(c => c.RegraId == r.Id).ToList();
                var zap = daRegra.Where(c => c.Meio == MeioDoConvite.WhatsAppPeloSistema).ToList();
                var agendaram = daRegra.Count(c => RegrasDaRetencao.AgendouDepois(r, c.Em, visitas[c.PacienteId]));
                var entregues = zap.Count(c => c.MensagemId is { } m && mensagens.GetValueOrDefault(m) is SituacaoDaMensagem.Entregue or SituacaoDaMensagem.Lida);
                var enviados = zap.Count(c => c.MensagemId is { } m && mensagens.GetValueOrDefault(m) is SituacaoDaMensagem.Enviada or SituacaoDaMensagem.Entregue or SituacaoDaMensagem.Lida);
                return new ResultadoDaRegra(r.Id, r.Nome, r.Ativa, r.JanelaDoResultadoEmDias, daRegra.Count, zap.Count, entregues,
                    zap.Count(c => c.MensagemId is { } m && mensagens.GetValueOrDefault(m) == SituacaoDaMensagem.Lida), daRegra.Count(c => c.Resposta != RespostaAoConvite.Nenhuma),
                    daRegra.Count(c => c.Resposta == RespostaAoConvite.QuerAgendar), daRegra.Count(c => c.Resposta == RespostaAoConvite.PararDeReceber), agendaram,
                    daRegra.Count == 0 ? null : Math.Round(100m * agendaram / daRegra.Count, 1, MidpointRounding.AwayFromZero),
                    RegrasDaRetencao.CustoEstimado(enviados, config.PrecoPorMensagem));
            })
            .Where(r => r.Ativa || r.Convidados > 0)
            .OrderByDescending(r => r.Convidados).ThenBy(r => r.Regra, StringComparer.Create(PtBr, true))
            .ToList();
        return new ResultadoDaRetencao(desde, Hoje, resultado);
    }

    public Task<Resultado<PreviaDoLote>> PreviaDoLoteAsync(Guid regraId, IReadOnlyCollection<Guid>? pacientes, CancellationToken ct = default) =>
        ExecutarAsync(pacientes is { Count: 1 } ? PermissoesDaRetencao.Trabalhar : PermissoesDaRetencao.EnviarEmLote, async () =>
        {
            var regra = await RegraAsync(regraId, paraAlterar: false, ct).ConfigureAwait(false);
            var (podem, naoPodem, paraConvidar) = await QuemPodeAsync(regra, pacientes, ct).ConfigureAwait(false);
            var vao = podem.Take(RegrasDaRetencao.LoteMaximo).ToList();
            var envioAgora = await EnvioAsync(ct).ConfigureAwait(false);
            var clinica = await ExecutorDaConfirmacaoPorWhatsApp.NomeDaClinicaAsync(Dados, ct).ConfigureAwait(false) ?? "Clínica";
            var modelo = ModelosDoWhatsApp.De(regra.Modelo);
            var exemplo = ModelosDoWhatsApp.TextoPreenchido(modelo, new ConviteNaMensagem(vao.Count > 0 ? vao[0].PrimeiroNome : "Maria", clinica));
            return new PreviaDoLote(regra.Id, regra.Nome, paraConvidar, vao.Select(p => p.PacienteId).ToList(),
                naoPodem.GroupBy(c => c).OrderBy(g => g.Key).Select(g => new ForaDoLote(g.Key, g.Count())).ToList(), Math.Max(0, podem.Count - vao.Count),
                envioAgora.PrecoPorMensagem, RegrasDaRetencao.CustoEstimado(vao.Count, envioAgora.PrecoPorMensagem), envio.NomeDoModeloDeRetencao(regra.Modelo), exemplo,
                envioAgora);
        }, ct);

    public Task<Resultado<LoteDeConvites>> ConvidarAsync(Guid regraId, IReadOnlyCollection<Guid> pacientes, CancellationToken ct = default) =>
        ExecutarAsync(pacientes is { Count: 1 } ? PermissoesDaRetencao.Trabalhar : PermissoesDaRetencao.EnviarEmLote, async () =>
        {
            ArgumentNullException.ThrowIfNull(pacientes);
            if (pacientes.Count == 0)
            {
                throw new RegraVioladaException("Escolha quem convidar.", "pacientes");
            }

            if (pacientes.Count > RegrasDaRetencao.LoteMaximo)
            {
                throw new RegraVioladaException($"Um lote tem no máximo {RegrasDaRetencao.LoteMaximo} convites: mande o resto em outro lote.", "pacientes");
            }

            var estado = await EnvioAsync(ct).ConfigureAwait(false);
            if (!estado.Ligado)
            {
                throw new RegraVioladaException(estado.PorQueDesligado ?? "O envio dos convites está desligado: nada foi enviado.", "envio");
            }

            var regra = await RegraAsync(regraId, paraAlterar: false, ct).ConfigureAwait(false);
            if (!regra.Vigente(Hoje))
            {
                throw new RegraVioladaException("Esta regra não está vigente (desativada ou fora da vigência): nada foi enviado.", "regra");
            }

            var clinica = await ExecutorDaConfirmacaoPorWhatsApp.NomeDaClinicaAsync(Dados, ct).ConfigureAwait(false)
                ?? throw new RegraVioladaException("Falta o nome da clínica (Integrações › Dados da clínica): ele vai na mensagem.", "clinica");

            // Confere de novo na hora: quem saiu da lista, já foi convidado ou não pode receber é pulado (nada sai para ele).
            var (podem, _, _) = await QuemPodeAsync(regra, pacientes, ct).ConfigureAwait(false);
            var porId = podem.ToDictionary(p => p.PacienteId);
            int enviados = 0, arquivo = 0, recusados = 0, naoSei = 0, ja = 0, pulados = 0;
            var entrega = new EntregaDoWhatsApp(Dados, envio, Relogio);
            var nomeDoModelo = envio.NomeDoModeloDeRetencao(regra.Modelo);
            foreach (var id in pacientes.Distinct())
            {
                if (!porId.TryGetValue(id, out var p))
                {
                    pulados++;
                    continue;
                }

                var chave = RegrasDaRetencao.Chave(regra.Id, id, Hoje);
                var mensagem = MensagemDeWhatsApp.Preparar(FinalidadeDaMensagem.ConviteDeRetencao, chave, nomeDoModelo, p.Celular, null, id, null, null, null, null, Autor, Agora);
                var convite = ConviteDeRetencao.PeloWhatsApp(regra.Id, id, mensagem.Id, Autor, Agora);
                Dados.Adicionar(convite);
                var pedido = new PedidoDeConviteDeWhatsApp(p.Celular, regra.Modelo, new ConviteNaMensagem(p.PrimeiroNome, clinica), chave);
                var feita = await entrega.EnviarAsync(mensagem, c => envio.EnviarConviteDeRetencaoAsync(pedido, c), Autor, "retencao.convite", nameof(Contraparte), id,
                    $"Convite de retenção \"{regra.Nome}\" pelo WhatsApp", ct).ConfigureAwait(false);
                switch (feita?.Situacao)
                {
                    case null:
                        ja++;
                        break;
                    case SituacaoDaMensagem.GravadaEmArquivo:
                        arquivo++;
                        break;
                    case SituacaoDaMensagem.Falhou:
                        recusados++;
                        break;
                    case SituacaoDaMensagem.SemConfirmacao or SituacaoDaMensagem.Preparada:
                        naoSei++;
                        break;
                    default:
                        enviados++;
                        break;
                }
            }

            return new LoteDeConvites(enviados, arquivo, recusados, naoSei, ja, pulados, RegrasDaRetencao.CustoEstimado(enviados + naoSei, estado.PrecoPorMensagem));
        }, ct);

    public Task<Resultado> RegistrarContatoAsync(Guid regraId, Guid pacienteId, MeioDoConvite meio, RespostaAoConvite resposta, string? resumo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRetencao.Trabalhar, async () =>
        {
            var regra = await RegraAsync(regraId, paraAlterar: false, ct).ConfigureAwait(false);
            var nome = await PacienteAsync(pacienteId, ct).ConfigureAwait(false);
            var convite = ConviteDeRetencao.PorContato(regra.Id, pacienteId, meio, resumo, resposta, Autor, Agora);
            Dados.Adicionar(convite);
            Dados.Adicionar(ContatoComPaciente.Registrar(pacienteId, meio switch
            {
                MeioDoConvite.Telefone => MeioDeContato.Telefone,
                MeioDoConvite.WhatsAppManual => MeioDeContato.WhatsApp,
                _ => MeioDeContato.Presencial,
            }, $"Convite para voltar ({regra.Nome}): {convite.Resumo}", Autor, Agora));
            Auditar("retencao.contato", nameof(Contraparte), pacienteId,
                $"Contato de retenção \"{regra.Nome}\" com {nome} por {RegrasDaRetencao.Rotulo(meio).ToLower(PtBr)}: {RegrasDaRetencao.Rotulo(resposta).ToLower(PtBr)}");
            if (resposta == RespostaAoConvite.PararDeReceber)
            {
                var preferencia = await PreferenciaAsync(pacienteId, ct).ConfigureAwait(false);
                if (preferencia.NaoReceberMais(MotivoDeNaoReceber.PacientePediu, null, Autor, Agora))
                {
                    Auditar("retencao.nao-receber", nameof(PreferenciaDeRetencao), pacienteId, $"{nome} pediu para não receber mais convites: saiu de todas as regras");
                }
            }

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> DispensarAsync(Guid regraId, Guid pacienteId, string? motivo, DateOnly? ate, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRetencao.Trabalhar, async () =>
        {
            var regra = await RegraAsync(regraId, paraAlterar: false, ct).ConfigureAwait(false);
            var nome = await PacienteAsync(pacienteId, ct).ConfigureAwait(false);
            var d = DispensaDaRetencao.Registrar(regra.Id, pacienteId, motivo, ate, Hoje, Autor, Agora);
            Dados.Adicionar(d);
            Auditar("retencao.dispensa", nameof(Contraparte), pacienteId,
                $"{nome} dispensado da regra \"{regra.Nome}\" {(ate is { } a ? $"até {a:dd/MM/yyyy}" : "sem prazo")}", d.Motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> NaoReceberMaisAsync(Guid pacienteId, MotivoDeNaoReceber motivo, string? observacao, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRetencao.Trabalhar, async () =>
        {
            var nome = await PacienteAsync(pacienteId, ct).ConfigureAwait(false);
            var preferencia = await PreferenciaAsync(pacienteId, ct).ConfigureAwait(false);
            if (!preferencia.NaoReceberMais(motivo, observacao, Autor, Agora))
            {
                throw new RegraVioladaException($"{nome} já está fora da retenção por este motivo.", "motivo");
            }

            Auditar("retencao.nao-receber", nameof(PreferenciaDeRetencao), pacienteId,
                $"{nome} fora de todas as regras de retenção: {RegrasDaRetencao.Rotulo(motivo).ToLower(PtBr)}", preferencia.ObservacaoDeNaoReceber);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> RegistrarAceiteAsync(Guid pacienteId, bool aceita, string? origem, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRetencao.Trabalhar, async () =>
        {
            var nome = await PacienteAsync(pacienteId, ct).ConfigureAwait(false);
            var preferencia = await PreferenciaAsync(pacienteId, ct).ConfigureAwait(false);
            preferencia.RegistrarAceite(aceita, origem, Autor, Agora);
            Auditar("retencao.aceite", nameof(PreferenciaDeRetencao), pacienteId,
                aceita ? $"{nome} aceitou receber os convites da clínica pelo WhatsApp ({preferencia.OrigemDoAceite})" : $"{nome} retirou o aceite dos convites");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<OpcoesDaRegra> OpcoesDaRegraAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRetencao.Configurar);
        var profissionais = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Ativo).Select(p => new { p.Id, p.Nome, p.Especialidade }), ct)
            .ConfigureAwait(false);
        var tipos = await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Ativo).Select(t => new { t.Id, t.Nome }), ct).ConfigureAwait(false);
        var especialidades = (await Dados.ListarAsync(Dados.Ler<EspecialidadeDaClinica>().Where(e => e.Ativa).Select(e => new { e.Nome, e.Ordem }), ct).ConfigureAwait(false))
            .OrderBy(e => e.Ordem).ThenBy(e => e.Nome, StringComparer.Create(PtBr, true)).Select(e => e.Nome).ToList();
        var convenios = await NomesDosConveniosAsync(ct).ConfigureAwait(false);
        var ordem = StringComparer.Create(PtBr, true);
        return new OpcoesDaRegra(profissionais.Select(p => new EscolhaDaRegra(p.Id, p.Nome)).OrderBy(p => p.Nome, ordem).ToList(),
            // A escolha vem do cadastro de especialidades (ativas, na ordem da clínica), não do texto dos profissionais.
            especialidades,
            tipos.Select(t => new EscolhaDaRegra(t.Id, t.Nome)).OrderBy(t => t.Nome, ordem).ToList(),
            convenios.Select(c => new EscolhaDaRegra(c.Key, c.Value)).OrderBy(c => c.Nome, ordem).ToList());
    }

    public Task<Resultado<Guid>> SalvarRegraAsync(Guid? regraId, DadosDaRegraDeRetencao dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRetencao.Configurar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            if (dados.ProfissionalId is { } p)
            {
                await ObterAsync(Dados.Ler<ProfissionalDaClinica>().Where(x => x.Id == p), "Escolha o profissional de novo.", "profissional", ct).ConfigureAwait(false);
            }

            if (dados.TipoDeAtendimentoId is { } t)
            {
                await ObterAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(x => x.Id == t), "Escolha o tipo de atendimento de novo.", "tipoDeAtendimento", ct)
                    .ConfigureAwait(false);
            }

            if (dados.ConvenioId is { } c)
            {
                await ObterAsync(Dados.Ler<ConvenioDeFaturamento>().Where(x => x.Id == c), "Escolha o convênio de novo.", "convenio", ct).ConfigureAwait(false);
            }

            RegraDeRetencao regra;
            if (regraId is { } id)
            {
                regra = await RegraAsync(id, paraAlterar: true, ct).ConfigureAwait(false);
                dados = dados with { Especialidade = await EscolhaDeEspecialidade.ConferirAsync(Dados, dados.Especialidade, regra.Especialidade, ct).ConfigureAwait(false) };
                var antes = Descrever(regra);
                regra.Alterar(dados, Autor, Agora);
                Auditar("retencao.regra-alterada", nameof(RegraDeRetencao), regra.Id, $"Regra de retenção \"{regra.Nome}\" alterada: {Descrever(regra)}", $"Antes: {antes}");
            }
            else
            {
                dados = dados with { Especialidade = await EscolhaDeEspecialidade.ConferirAsync(Dados, dados.Especialidade, null, ct).ConfigureAwait(false) };
                regra = RegraDeRetencao.Criar(dados, Autor, Agora);
                Dados.Adicionar(regra);
                Auditar("retencao.regra-criada", nameof(RegraDeRetencao), regra.Id, $"Regra de retenção \"{regra.Nome}\" criada: {Descrever(regra)}");
            }

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return regra.Id;
        }, ct);

    public Task<Resultado> DesativarRegraAsync(Guid regraId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRetencao.Configurar, async () =>
        {
            var regra = await RegraAsync(regraId, paraAlterar: true, ct).ConfigureAwait(false);
            regra.Desativar(Autor, Agora);
            Auditar("retencao.regra-desativada", nameof(RegraDeRetencao), regra.Id, $"Regra de retenção \"{regra.Nome}\" desativada");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> ReativarRegraAsync(Guid regraId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRetencao.Configurar, async () =>
        {
            var regra = await RegraAsync(regraId, paraAlterar: true, ct).ConfigureAwait(false);
            regra.Reativar(Autor, Agora);
            Auditar("retencao.regra-reativada", nameof(RegraDeRetencao), regra.Id, $"Regra de retenção \"{regra.Nome}\" reativada");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> SalvarEnvioAsync(bool convitesLigados, decimal? precoPorMensagem, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRetencao.Configurar, async () =>
        {
            var config = await ConfiguracaoAsync(paraAlterar: true, ct).ConfigureAwait(false);
            config.Definir(convitesLigados, precoPorMensagem, Autor, Agora);
            Auditar("retencao.envio", nameof(ConfiguracaoDaRetencao), config.Id,
                $"Convites de retenção pelo WhatsApp {(convitesLigados ? "ligados" : "desligados")}; preço por mensagem de marketing "
                + (config.PrecoPorMensagem is { } p ? $"R$ {p.ToString("0.0000", PtBr)}" : "não informado"));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    // ───────────── Leitura e avaliação ─────────────

    /// <summary>Um paciente da base, como a tela e o envio precisam (nome para chamar, idade, telefone, consentimentos).</summary>
    private sealed record Pessoa(Guid PacienteId, string Nome, string? Telefone, DateOnly? Nascimento, bool ConsenteWhatsApp, bool AceitaConvites, PacienteNaRetencao ParaRegra);

    private sealed record VisitaDoPaciente(Guid PacienteId, VisitaNaRetencao Visita);

    private sealed record Avaliado(PacienteNaRetencao Paciente, AvaliacaoDaRetencao Avaliacao, ConviteDeRetencao? Convite);

    private sealed record Base(IReadOnlyList<Pessoa> Pessoas, ILookup<Guid, VisitaNaRetencao> Visitas, ILookup<Guid, ConviteDeRetencao> Convites,
        ILookup<Guid, DispensaDaRetencao> Dispensas, IReadOnlyDictionary<Guid, SituacaoDaMensagem> Mensagens, IReadOnlyDictionary<Guid, string> Motivos)
    {
        public Pessoa? De(Guid id) => Pessoas.FirstOrDefault(p => p.PacienteId == id);
    }

    /// <summary>A agenda, as fichas, os convites e as dispensas de uma vez (ou só dos pacientes pedidos), para avaliar todas as regras.</summary>
    private async Task<Base> LerBaseAsync(IReadOnlyCollection<Guid>? soEstes, DateOnly convitesDesde, CancellationToken ct)
    {
        var lista = soEstes?.Distinct().ToList();
        var contrapartes = Dados.Ler<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Paciente);
        if (lista is not null) contrapartes = contrapartes.Where(c => lista.Contains(c.Id));
        var linhas = await Dados.ListarAsync(
            from c in contrapartes
            join f in Dados.Ler<Paciente>() on c.Id equals f.Id into fichas
            from f in fichas.DefaultIfEmpty()
            join pr in Dados.Ler<PreferenciaDeRetencao>() on c.Id equals pr.Id into prefs
            from pr in prefs.DefaultIfEmpty()
            select new
            {
                c.Id, c.Nome, NomeSocial = f == null ? null : f.NomeSocial, Nascimento = f == null ? null : f.DataDeNascimento, c.Telefone, c.Ativa,
                Mesclado = f != null && f.MescladoNoId != null, ConsenteWhatsApp = c.Consentimento.WhatsApp, Aceita = pr != null && pr.AceitaConvites,
                NaoRecebe = pr != null && pr.NaoRecebe,
            }, ct).ConfigureAwait(false);
        var retornos = Dados.Ler<RetornoDevido>().Where(r => r.Situacao == SituacaoDoRetorno.Aberto);
        if (lista is not null) retornos = retornos.Where(r => lista.Contains(r.PacienteId));
        var comRetorno = (await Dados.ListarAsync(retornos.Select(r => r.PacienteId), ct).ConfigureAwait(false)).ToHashSet();
        var hoje = Hoje;
        var desde = new DateTimeOffset(convitesDesde.ToDateTime(TimeOnly.MinValue), Agora.Offset);
        var agenda = Dados.Ler<Agendamento>().Where(a => a.Situacao == SituacaoDoAgendamento.Atendido
            || (a.Data >= hoje && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado)) || a.CriadoEm >= desde);
        if (lista is not null) agenda = agenda.Where(a => lista.Contains(a.PacienteId));
        var visitas = (await VisitasAsync(agenda, ct).ConfigureAwait(false)).ToLookup(v => v.PacienteId, v => v.Visita);
        var convitesQ = Dados.Ler<ConviteDeRetencao>().Where(c => c.Em >= desde);
        if (lista is not null) convitesQ = convitesQ.Where(c => lista.Contains(c.PacienteId));
        var convites = await Dados.ListarAsync(convitesQ, ct).ConfigureAwait(false);
        var dispensasQ = Dados.Ler<DispensaDaRetencao>().Where(d => d.Ate == null || d.Ate >= hoje);
        if (lista is not null) dispensasQ = dispensasQ.Where(d => lista.Contains(d.PacienteId));
        var dispensas = await Dados.ListarAsync(dispensasQ, ct).ConfigureAwait(false);
        var mensagens = await SituacoesAsync(convites, ct).ConfigureAwait(false);
        var comMensagem = convites.Where(c => c.MensagemId != null).Select(c => c.MensagemId!.Value).ToList();
        var motivos = comMensagem.Count == 0 ? new Dictionary<Guid, string>()
            : (await Dados.ListarAsync(Dados.Ler<MensagemDeWhatsApp>().Where(m => comMensagem.Contains(m.Id) && m.Motivo != null).Select(m => new { m.Id, m.Motivo }), ct)
                .ConfigureAwait(false)).ToDictionary(m => m.Id, m => m.Motivo!);
        var pessoas = linhas.Select(l => new Pessoa(l.Id, Paciente.NomeParaChamar(l.Nome, l.NomeSocial), l.Telefone, l.Nascimento, l.ConsenteWhatsApp, l.Aceita,
            new PacienteNaRetencao(l.Id, l.Nascimento, l.Ativa, l.Mesclado, l.NaoRecebe, comRetorno.Contains(l.Id)))).ToList();
        return new Base(pessoas, visitas, convites.ToLookup(c => c.PacienteId), dispensas.ToLookup(d => d.PacienteId), mensagens, motivos);
    }

    private async Task<List<VisitaDoPaciente>> VisitasAsync(IQueryable<Agendamento> agenda, CancellationToken ct) =>
        (await Dados.ListarAsync(
            from a in agenda
            join p in Dados.Ler<ProfissionalDaClinica>() on a.ProfissionalId equals p.Id
            select new { a.PacienteId, a.ProfissionalId, p.Especialidade, a.TipoDeAtendimentoId, a.ConvenioId, a.Data, a.Situacao, a.CriadoEm }, ct).ConfigureAwait(false))
        .Select(v => new VisitaDoPaciente(v.PacienteId, new VisitaNaRetencao(v.ProfissionalId, v.Especialidade, v.TipoDeAtendimentoId, v.ConvenioId, v.Data, v.Situacao, v.CriadoEm)))
        .ToList();

    private async Task<Dictionary<Guid, SituacaoDaMensagem>> SituacoesAsync(IReadOnlyCollection<ConviteDeRetencao> convites, CancellationToken ct)
    {
        var ids = convites.Where(c => c.MensagemId != null).Select(c => c.MensagemId!.Value).Distinct().ToList();
        return ids.Count == 0 ? []
            : (await Dados.ListarAsync(Dados.Ler<MensagemDeWhatsApp>().Where(m => ids.Contains(m.Id)).Select(m => new { m.Id, m.Situacao }), ct).ConfigureAwait(false))
                .ToDictionary(m => m.Id, m => m.Situacao);
    }

    private List<Avaliado> Avaliar(RegraDeRetencao regra, Base b)
    {
        var hoje = Hoje;
        return b.Pessoas
            .Select(p =>
            {
                var convites = b.Convites[p.PacienteId].Where(c => c.RegraId == regra.Id).ToList();
                var a = RegrasDaRetencao.Avaliar(regra, p.ParaRegra, b.Visitas[p.PacienteId], convites.Select(c => new ConviteFeito(c.Em, c.Resposta, c.Meio)),
                    b.Dispensas[p.PacienteId], hoje);
                return new Avaliado(p.ParaRegra, a, convites.OrderByDescending(c => c.Em).FirstOrDefault());
            })
            .Where(x => x.Avaliacao.Cai || x.Avaliacao.Fora is not null)
            .ToList();
    }

    /// <summary>Quem do pedido pode receber o convite agora (na regra, para convidar, com aceite e celular), e por que os outros não.</summary>
    private async Task<(List<(Guid PacienteId, string PrimeiroNome, string Celular)> Podem, List<CanalDoConvite> NaoPodem, int ParaConvidar)> QuemPodeAsync(RegraDeRetencao regra,
        IReadOnlyCollection<Guid>? pacientes, CancellationToken ct)
    {
        var b = await LerBaseAsync(pacientes, Hoje.AddDays(-RegraDeRetencao.IntervaloMaximo - RegraDeRetencao.JanelaMaxima), ct).ConfigureAwait(false);
        var avaliados = Avaliar(regra, b).Where(a => RegrasDaRetencao.PodeConvidar(a.Avaliacao)).ToList();
        var ordem = pacientes?.ToList();
        if (ordem is not null) avaliados = avaliados.OrderBy(a => ordem.IndexOf(a.Paciente.PacienteId)).ToList();
        else avaliados = avaliados.OrderByDescending(a => a.Avaliacao.DiasSem).ToList();
        var podem = new List<(Guid, string, string)>();
        var naoPodem = new List<CanalDoConvite>();
        foreach (var a in avaliados)
        {
            var p = b.De(a.Paciente.PacienteId)!;
            var canal = RegrasDaRetencao.Canal(p.Telefone, p.ConsenteWhatsApp, p.AceitaConvites);
            if (canal == CanalDoConvite.PodeReceber)
            {
                podem.Add((p.PacienteId, RegraDaConfirmacaoPorWhatsApp.PrimeiroNome(p.Nome), TelefoneCelular.Normalizar(p.Telefone)!));
            }
            else
            {
                naoPodem.Add(canal);
            }
        }

        return (podem, naoPodem, avaliados.Count);
    }

    private PacienteDaRetencaoNaTela NaTela(RegraDeRetencao regra, Avaliado a, Base b, Nomes nomes)
    {
        var p = b.De(a.Paciente.PacienteId)!;
        var u = a.Avaliacao.Ultimo!;
        var c = a.Convite;
        var convite = c is null ? null
            : new ConviteNaTela(c.Id, c.Em, c.Meio, c.PorNome, c.MensagemId is { } m && b.Mensagens.TryGetValue(m, out var s) ? s : null,
                c.MensagemId is { } mm && b.Motivos.TryGetValue(mm, out var motivo) ? motivo : null, c.Resposta, c.RespondidoEm, c.Resumo);
        return new PacienteDaRetencaoNaTela(p.PacienteId, p.Nome, p.Nascimento is { } n ? Paciente.Idade(n, Hoje) : null, p.Telefone, u.Data, a.Avaliacao.DiasSem,
            nomes.Profissionais.GetValueOrDefault(u.ProfissionalId) ?? "Profissional", u.TipoDeAtendimentoId is { } t ? nomes.Tipos.GetValueOrDefault(t) : null,
            u.ConvenioId is { } cv ? nomes.Convenios.GetValueOrDefault(cv) : null, a.Avaliacao.Estado, a.Avaliacao.PodeConvidarEm,
            RegrasDaRetencao.Canal(p.Telefone, p.ConsenteWhatsApp, p.AceitaConvites), convite, regra.ProfissionalId ?? u.ProfissionalId, p.AceitaConvites,
            u.ProfissionalId, u.Especialidade);
    }

    private sealed record Nomes(IReadOnlyDictionary<Guid, string> Profissionais, IReadOnlyDictionary<Guid, string> Tipos, IReadOnlyDictionary<Guid, string> Convenios);

    private async Task<Nomes> NomesAsync(CancellationToken ct) => new(
        (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Select(p => new { p.Id, p.Nome }), ct).ConfigureAwait(false)).ToDictionary(p => p.Id, p => p.Nome),
        (await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Select(t => new { t.Id, t.Nome }), ct).ConfigureAwait(false)).ToDictionary(t => t.Id, t => t.Nome),
        await NomesDosConveniosAsync(ct).ConfigureAwait(false));

    private RegraDeRetencaoNaTela NaTela(RegraDeRetencao r, Nomes nomes, int naLista, int paraConvidar) =>
        new(r.Id, r.Nome, r.Tipo, r.Dias, r.ProfissionalId, r.ProfissionalId is { } p ? nomes.Profissionais.GetValueOrDefault(p) : null, r.Especialidade,
            r.TipoDeAtendimentoId, r.TipoDeAtendimentoId is { } t ? nomes.Tipos.GetValueOrDefault(t) : null, r.IdadeMinima, r.IdadeMaxima, r.Pagamento, r.ConvenioId,
            r.ConvenioId is { } c ? nomes.Convenios.GetValueOrDefault(c) : null, r.Modelo, r.IntervaloEmDias, r.JanelaDoResultadoEmDias, r.VigenteDesde, r.VigenteAte,
            r.Ativa, r.Vigente(Hoje), r.CriadaPorNome, r.CriadaEm, r.AlteradaPorNome, r.AlteradaEm, Resumo(r, nomes), naLista, paraConvidar);

    /// <summary>A regra em português, para a lista de regras e a trilha.</summary>
    private static string Resumo(RegraDeRetencao r, Nomes nomes)
    {
        var partes = new List<string>
        {
            r.Tipo == TipoDaRegraDeRetencao.SemTipoDeAtendimento
                ? $"Sem {(r.TipoDeAtendimentoId is { } t ? nomes.Tipos.GetValueOrDefault(t) ?? "o tipo escolhido" : "o tipo escolhido").ToLower(PtBr)} há {r.Dias} dias"
                : $"Sem atendimento há {r.Dias} dias",
        };
        if (r.ProfissionalId is { } p) partes.Add($"com {nomes.Profissionais.GetValueOrDefault(p) ?? "o profissional"}");
        if (r.Especialidade is { } e) partes.Add(e);
        if (r.IdadeMinima is { } min && r.IdadeMaxima is { } max) partes.Add($"{min} a {max} anos");
        else if (r.IdadeMinima is { } mi) partes.Add($"{mi} anos ou mais");
        else if (r.IdadeMaxima is { } ma) partes.Add($"até {ma} anos");
        if (r.Pagamento == PagamentoNaRetencao.Particular) partes.Add("só particular");
        if (r.Pagamento == PagamentoNaRetencao.Convenio) partes.Add(r.ConvenioId is { } c ? $"só {nomes.Convenios.GetValueOrDefault(c) ?? "o convênio"}" : "só convênio");
        return string.Join(" · ", partes);
    }

    private static string Descrever(RegraDeRetencao r) => string.Create(CultureInfo.InvariantCulture,
        $"{r.Tipo}, {r.Dias} dias, profissional {r.ProfissionalId?.ToString() ?? "qualquer"}, especialidade {r.Especialidade ?? "qualquer"}, tipo {r.TipoDeAtendimentoId?.ToString() ?? "—"}, idade {r.IdadeMinima?.ToString(CultureInfo.InvariantCulture) ?? "—"}–{r.IdadeMaxima?.ToString(CultureInfo.InvariantCulture) ?? "—"}, {r.Pagamento}, modelo {r.Modelo}, intervalo {r.IntervaloEmDias} dias, janela {r.JanelaDoResultadoEmDias} dias, vigência {r.VigenteDesde:dd/MM/yyyy}–{r.VigenteAte?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "sem fim"}");

    private static int Ordem(EstadoNaRetencao e) => e switch
    {
        EstadoNaRetencao.QuerAgendar => 0,
        EstadoNaRetencao.ParaConvidar => 1,
        EstadoNaRetencao.Convidado => 2,
        _ => 3,
    };

    private async Task<EnvioDaRetencao> EnvioAsync(CancellationToken ct)
    {
        var config = await ConfiguracaoAsync(paraAlterar: false, ct).ConfigureAwait(false);
        var porque = envio.Modo == ModoDoEnvioDeWhatsApp.Desligado || !envio.Configurado
            ? "O WhatsApp oficial está desligado neste servidor (a clínica ainda não cadastrou o número na Meta). Nenhum convite sai: trabalhe a lista por telefone e registre o contato."
            : !config.ConvitesLigados
                ? "Os convites pelo WhatsApp estão desligados. Ligar é decisão da direção (LGPD: mensagem de marketing a terceiro), em Retenção › Configurar › Envio e preço."
                : null;
        return new EnvioDaRetencao(porque is null, config.ConvitesLigados, envio.Modo, porque, config.PrecoPorMensagem, config.AlteradaEm,
            string.IsNullOrEmpty(config.AlteradaPorNome) ? null : config.AlteradaPorNome);
    }

    private async Task<ConfiguracaoDaRetencao> ConfiguracaoAsync(bool paraAlterar, CancellationToken ct)
    {
        var consulta = paraAlterar ? Dados.Consultar<ConfiguracaoDaRetencao>() : Dados.Ler<ConfiguracaoDaRetencao>();
        var config = await Dados.PrimeiroAsync(consulta.Where(c => c.Id == ConfiguracaoDaRetencao.IdUnico), ct).ConfigureAwait(false);
        if (config is null)
        {
            config = ConfiguracaoDaRetencao.Padrao();
            if (paraAlterar) Dados.Adicionar(config);
        }

        return config;
    }

    private Task<RegraDeRetencao> RegraAsync(Guid id, bool paraAlterar, CancellationToken ct) =>
        ObterAsync((paraAlterar ? Dados.Consultar<RegraDeRetencao>() : Dados.Ler<RegraDeRetencao>()).Where(r => r.Id == id), "Regra não encontrada: recarregue a tela.", "regra", ct);

    private async Task<string> PacienteAsync(Guid id, CancellationToken ct)
    {
        var p = await ObterAsync(
            from c in Dados.Ler<Contraparte>().Where(c => c.Id == id && c.Tipo == TipoDeContraparte.Paciente)
            join f in Dados.Ler<Paciente>() on c.Id equals f.Id into fichas
            from f in fichas.DefaultIfEmpty()
            select new { c.Nome, NomeSocial = f == null ? null : f.NomeSocial }, "Paciente não encontrado: recarregue a tela.", "paciente", ct).ConfigureAwait(false);
        return Paciente.NomeParaChamar(p.Nome, p.NomeSocial);
    }

    private async Task<PreferenciaDeRetencao> PreferenciaAsync(Guid pacienteId, CancellationToken ct)
    {
        var p = await Dados.PrimeiroAsync(Dados.Consultar<PreferenciaDeRetencao>().Where(x => x.Id == pacienteId), ct).ConfigureAwait(false);
        if (p is null)
        {
            p = PreferenciaDeRetencao.Nova(pacienteId);
            Dados.Adicionar(p);
        }

        return p;
    }
}
