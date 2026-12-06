using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Faturamento.Servicos;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// O dia do paciente na clínica: chegada (com a conferência do telefone e da carteirinha), atendimento, falta, a declaração
/// de comparecimento e a entrega ao faturamento. Atendimento de convênio marcado atendido cria o rascunho da guia pelo
/// caso de uso do faturamento (ServicoDeGuias.AdicionarRascunhoAsync) no MESMO salvamento; se o rascunho não puder nascer, o
/// atendimento fica atendido com "guia pendente" e o motivo, e o faturamento resolve (docs/decisoes/recepcao.md).
/// </summary>
public sealed partial class ServicoDoAtendimento(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario,
    CDML.Aplicacao.Recursos.IServicoDeRecursos? recursos = null)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDoAtendimento
{
    /// <summary>Quantas vezes o salvamento tenta de novo quando outra guia pegou o mesmo número no mesmo instante.</summary>
    private const int Tentativas = 5;

    public Task<Resultado> DesfazerChegadaAsync(Guid agendamentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.RegistrarChegada, async () =>
        {
            var a = await AgendamentoAsync(agendamentoId, ct).ConfigureAwait(false);
            var registrada = a.ChegouEm?.ToOffset(Agora.Offset);
            var porQuem = a.ChegadaPorNome;
            a.DesfazerChegada(Autor, Agora);
            Auditar("recepcao.chegada-desfeita", nameof(Agendamento), a.Id,
                $"Chegada desfeita (registrada às {registrada:HH\\:mm}{(porQuem is null ? null : $" por {porQuem}")}); o horário volta a {(a.Situacao == SituacaoDoAgendamento.Confirmado ? "confirmado" : "agendado")}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> RegistrarChegadaAsync(Guid agendamentoId, ConferenciaDaChegada conferencia, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.RegistrarChegada, async () =>
        {
            ArgumentNullException.ThrowIfNull(conferencia);
            // Os padrões do primeiro uso antes de qualquer mudança (a categoria da receita da conta prevista abaixo), salvos logo.
            if (await CDML.Aplicacao.Implantacao.PadroesDoPrimeiroUso.GarantirDoBalcaoAsync(Dados, Autor, Agora, Hoje, Trilha, gaveta: false, ct).ConfigureAwait(false))
            {
                await Dados.SalvarAsync(ct).ConfigureAwait(false);
            }

            var a = await AgendamentoAsync(agendamentoId, ct).ConfigureAwait(false);

            // Tudo o que pode recusar vem antes de qualquer mudança: a chegada, o telefone e a carteirinha entram juntos ou nada entra.
            a.ConferirChegada(Hoje);
            // v92: escolher o cartão ou a assistência sem ANS é ficar no particular, com a tabela dele.
            var (convenioNovo, tabelaNova) = await ConvenioSemTiss.SepararAsync(Dados, conferencia.ConvenioId, ct).ConfigureAwait(false);
            if (conferencia.TrocarConvenio && (convenioNovo != a.ConvenioId || tabelaNova != a.TabelaDoConvenioId))
            {
                if (conferencia.ConvenioId is { } novo)
                {
                    await ObterAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Id == novo && c.Situacao == SituacaoDoConvenio.Ativo),
                        "Este convênio não está ativo: escolha outro, ou particular.", "convenio", ct).ConfigureAwait(false);
                }

                var trocouATabela = convenioNovo is null && a.ConvenioId is null && tabelaNova != a.TabelaDoConvenioId;
                a.TrocarConvenio(convenioNovo, tabelaNova);
                if (trocouATabela)
                {
                    // Particular que passou a outra tabela (cartão): a conta prevista sem pagamento sai e entra de novo pelo preço novo.
                    await ContaDoAgendamento.RefazerPrevistaAsync(Dados, a, Autor, Agora, Hoje, Trilha, ct).ConfigureAwait(false);
                }
                else
                {
                    await AlinharContaDoAtendimentoAsync(a, ct).ConfigureAwait(false); // virou convênio: a conta prevista do particular sai; virou particular: entra
                }
            }

            a.MarcarPrioridade(conferencia.Prioridade);
            _ = Paciente.Telefone(conferencia.Telefone, "telefone");
            if (a.ConvenioId is not null && !string.IsNullOrWhiteSpace(conferencia.NumeroDaCarteirinha) && conferencia.NumeroDaCarteirinha.Trim().Length > 20)
            {
                throw new RegraVioladaException("O número da carteirinha tem até 20 caracteres (TISS).", "numero");
            }

            var paciente = await ObterAsync(Dados.Consultar<Contraparte>().Where(c => c.Id == a.PacienteId), "Paciente não encontrado.", null, ct).ConfigureAwait(false);
            var conferido = new List<string>();
            var telefone = string.IsNullOrWhiteSpace(conferencia.Telefone) ? null : conferencia.Telefone.Trim();
            if (telefone != paciente.Telefone && telefone is not null)
            {
                paciente.DefinirContato(paciente.Email, telefone, paciente.Endereco);
                conferido.Add("telefone atualizado");
            }

            var endereco = string.IsNullOrWhiteSpace(conferencia.Endereco) ? null : conferencia.Endereco.Trim();
            if (endereco is not null && endereco != paciente.Endereco)
            {
                paciente.DefinirContato(paciente.Email, paciente.Telefone, endereco);
                conferido.Add("endereço atualizado");
            }

            if (conferencia.PagamentoEscolhido is { } forma)
            {
                conferido.Add($"pagamento escolhido na chegada: {(forma == PagamentoNaChegada.Particular ? "particular" : "convênio")}");
            }

            if (conferencia.TrocarConvenio)
            {
                conferido.Add(a.ConvenioId is not null ? "convênio trocado" : a.TabelaDoConvenioId is not null ? "particular pela tabela do convênio" : "passou a particular");
            }

            if (conferencia.Prioridade != CondicaoDePrioridade.Nenhuma)
            {
                conferido.Add("prioridade: " + string.Join(", ", RegrasDaFila.Todas.Where(c => conferencia.Prioridade.HasFlag(c)).Select(RegrasDaFila.Rotulo)));
            }

            if (a.ConvenioId is { } convenioId && !string.IsNullOrWhiteSpace(conferencia.NumeroDaCarteirinha))
            {
                conferido.Add(await ConferirCarteirinhaAsync(a.PacienteId, convenioId, conferencia.NumeroDaCarteirinha, conferencia.ValidadeDaCarteirinha, "na chegada", ct).ConfigureAwait(false));
            }

            a.RegistrarChegada(Hoje, Autor, Agora);
            Auditar("recepcao.chegada", nameof(Agendamento), a.Id, $"Chegada de {paciente.Nome} às {Agora:HH\\:mm}" + (conferido.Count > 0 ? $" ({string.Join(", ", conferido)})" : string.Empty));
            // Pacote (dono, 25/11/2026): quando o profissional não usa o sistema (ex.: fisioterapia), ninguém vai finalizar o
            // atendimento: a sessão sai na chegada. Com médico no sistema, sai no finalizar (ou no "atendido" da recepção).
            if (a.ConvenioId is null && !await ProfissionalUsaOSistemaAsync(a.ProfissionalId, ct).ConfigureAwait(false))
            {
                await BaixarSessaoDoPacoteAsync(a, ct).ConfigureAwait(false);
            }

            // Conferência do primeiro uso (26/11/2026): marcado ANTES de existir preço, a conta prevista não nasceu e o "Cobrar" ficava sem
            // valor. Na chegada, o particular sem conta (e sem pacote que cubra) ganha a conta prevista pelo preço vigente (v104: a regra única).
            await ContaDoAgendamento.LancarSeFaltarSemSalvarAsync(Dados, a, Autor, Agora, Hoje, Trilha, "na chegada, pelo preço vigente da tabela", ct).ConfigureAwait(false);

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    /// <summary>O profissional usa o sistema quando a agenda dele está ligada a um usuário (é ele quem finaliza o atendimento).</summary>
    private Task<bool> ProfissionalUsaOSistemaAsync(Guid profissionalId, CancellationToken ct) =>
        Dados.ExisteAsync(Dados.Ler<AgendaDoProfissional>().Where(g => g.Id == profissionalId && g.UsuarioId != null), ct);

    public Task<Resultado> IniciarAtendimentoAsync(Guid agendamentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.RegistrarChegada, async () =>
        {
            var a = await AgendamentoAsync(agendamentoId, ct).ConfigureAwait(false);
            a.IniciarAtendimento(Agora);
            Auditar("recepcao.em-atendimento", nameof(Agendamento), a.Id, $"Atendimento iniciado às {Agora:HH\\:mm}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<AtendimentoConcluido>> MarcarAtendidoAsync(Guid agendamentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.RegistrarChegada, () => ConcluirAsync(agendamentoId, primeiraVez: true, null, ct), ct);

    public Task<Resultado<AtendimentoConcluido>> CriarGuiaPendenteAsync(Guid agendamentoId, string? codigoDoProcedimento = null, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Lancar, () => ConcluirAsync(agendamentoId, primeiraVez: false, codigoDoProcedimento, ct), ct);

    public Task<Resultado> RegistrarFaltaAsync(Guid agendamentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.RegistrarChegada, async () =>
        {
            var a = await AgendamentoAsync(agendamentoId, ct).ConfigureAwait(false);
            a.RegistrarFalta(Autor, Agora, AgoraNaClinica);
            Auditar("recepcao.falta", nameof(Agendamento), a.Id, $"Falta registrada no horário de {a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm}");
            await TrocarSalaDaTeleconsultaAsync(a, ct).ConfigureAwait(false);
            await AlinharContaDoAtendimentoAsync(a, ct).ConfigureAwait(false);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    /// <summary>v110: o motivo que a trilha guarda ao desfazer a falta.</summary>
    public const string MotivoDaFaltaDesfeita = "O paciente chegou depois de a falta ser registrada";

    public Task<Resultado<FaltaDesfeita>> DesfazerFaltaAsync(Guid agendamentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.RegistrarChegada, () => FaltaDesfeitaAsync(agendamentoId, MotivoDaFaltaDesfeita, peloGerente: false, ct), ct);

    /// <param name="peloGerente">v111: a correção do gerente (a falta de outro dia), com o motivo dele e a ação própria na trilha.</param>
    private async Task<FaltaDesfeita> FaltaDesfeitaAsync(Guid agendamentoId, string motivo, bool peloGerente, CancellationToken ct)
    {
        var a = await AgendamentoAsync(agendamentoId, ct).ConfigureAwait(false);
        var registrada = a.FaltaEm?.ToOffset(Agora.Offset);
        var porQuem = a.FaltaPorNome;
        a.DesfazerFalta(Autor, Hoje, peloGerente);
        var volta = a.Situacao == SituacaoDoAgendamento.Confirmado ? "confirmado" : "agendado";
        Auditar(peloGerente ? "recepcao.falta-desfeita-pelo-gerente" : "recepcao.falta-desfeita", nameof(Agendamento), a.Id,
            $"Falta desfeita (registrada às {registrada:HH\\:mm}{(porQuem is null ? null : $" por {porQuem}")}); o horário de {a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm} volta a {volta}",
            motivo);
        // A falta cancelou a conta prevista e liberou a chave: ela volta como estava (o valor combinado também), no mesmo salvar e uma
        // só; a cancelada à mão fica (ContaDoAgendamento.VoltarDaFaltaSemSalvarAsync).
        await ContaDoAgendamento.VoltarDaFaltaSemSalvarAsync(Dados, a, Autor, Agora, Hoje, Trilha, motivo, ct).ConfigureAwait(false);
        await NotaDaFaltaDesfeitaNoCrmAsync(a, ct).ConfigureAwait(false);
        var sobreposicao = await SobreposicaoAsync(a, ct).ConfigureAwait(false);
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return new FaltaDesfeita(a.Situacao, sobreposicao);
    }

    /// <summary>
    /// v110: a sincronização do CRM já pode ter escrito "Faltou" e o "Retorno: ligar para remarcar" na linha do tempo (chave
    /// ag:{id}:falta, uma vez por horário). Nada se apaga: entra a nota de que a falta foi desfeita, uma vez também (a chave é única por
    /// contato), para ninguém ligar à toa.
    /// </summary>
    private async Task NotaDaFaltaDesfeitaNoCrmAsync(Agendamento a, CancellationToken ct)
    {
        var (falta, desfeita) = ($"ag:{a.Id}:falta", $"ag:{a.Id}:falta-desfeita");
        var marcas = await Dados.ListarAsync(Dados.Ler<CDML.Dominio.Crm.InteracaoDoCrm>().Where(i => i.AgendamentoId == a.Id && (i.Chave == falta || i.Chave == desfeita))
            .Select(i => new { i.ContatoId, i.Chave }), ct).ConfigureAwait(false);
        if (marcas.FirstOrDefault(m => m.Chave == falta) is not { } daFalta || marcas.Any(m => m.Chave == desfeita)) return;
        Dados.Adicionar(CDML.Dominio.Crm.InteracaoDoCrm.Registrar(daFalta.ContatoId, CDML.Dominio.Crm.TipoDeInteracao.Nota,
            $"Falta desfeita: chegou à consulta de {a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm}. O retorno para remarcar não é mais preciso.", Autor.Nome, Agora, a.Id, desfeita));
    }

    /// <summary>v110: depois da falta, o horário ficou livre e pode ter recebido outro (encaixe): diz quem, para a recepção combinar a ordem.</summary>
    private async Task<string?> SobreposicaoAsync(Agendamento a, CancellationToken ct)
    {
        if (a.SemHorario) return null;
        var doDia = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(x => x.ProfissionalId == a.ProfissionalId && x.Data == a.Data && x.Id != a.Id), ct).ConfigureAwait(false);
        var outro = doDia.Where(x => x.Ocupa && x.Inicio < a.Fim && a.Inicio < x.Fim).OrderBy(x => x.Inicio).FirstOrDefault();
        if (outro is null) return null;
        var nome = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == outro.PacienteId).Select(c => c.Nome), ct).ConfigureAwait(false) ?? "outro paciente";
        return $"o horário das {a.Inicio:HH\\:mm} já tem {nome} ({outro.Inicio:HH\\:mm} às {outro.Fim:HH\\:mm})";
    }

    public Task<Resultado<DeclaracaoDeComparecimento>> EmitirDeclaracaoAsync(Guid agendamentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.RegistrarChegada, async () =>
        {
            var a = await ObterAsync(Dados.Ler<Agendamento>().Where(x => x.Id == agendamentoId), "Agendamento não encontrado.", null, ct).ConfigureAwait(false);
            if (a.ChegouEm is null)
            {
                throw new RegraVioladaException("A declaração de comparecimento é de quem veio: registre a chegada primeiro.", "situacao");
            }

            var c = await ObterAsync(Dados.Ler<Contraparte>().Where(x => x.Id == a.PacienteId), "Paciente não encontrado.", null, ct).ConfigureAwait(false);
            var f = await Dados.PrimeiroAsync(Dados.Ler<Paciente>().Where(x => x.Id == a.PacienteId), ct).ConfigureAwait(false);
            var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
            var agora = Agora;

            // A mesma regra do consultório (uma regra, um lugar): chegada; saída registrada ou a hora do atendido; sem as duas, nula.
            var declaracao = CDML.Aplicacao.Consultorio.RegrasDaDeclaracao.Montar(a, Paciente.NomeParaChamar(c.Nome, f?.NomeSocial), f?.DataDeNascimento, config,
                Autor.Nome, agora);
            var codigo = declaracao.Codigo;
            Dados.Adicionar(DeclaracaoEmitida.Registrar(a, codigo, Autor, agora));
            Auditar("recepcao.declaracao", nameof(Agendamento), a.Id, $"Declaração de comparecimento {codigo} emitida para {c.Nome}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return declaracao;
        }, ct);

    /// <summary>
    /// Marca atendido (primeira vez) ou só tenta de novo a guia pendente (faturamento) e, no convênio, cria o rascunho da guia no
    /// mesmo salvamento. A regra do faturamento que recusa o rascunho vira "guia pendente" com a frase dela; número de guia
    /// repetido (outra guia no mesmo instante) tenta de novo; se ainda assim não grava, o atendimento é gravado sozinho, pendente.
    /// </summary>
    /// <param name="foraDoSistema">v111: o motivo do gerente; o atendimento feito no papel ou em outro sistema entra como atendido.</param>
    private async Task<AtendimentoConcluido> ConcluirAsync(Guid agendamentoId, bool primeiraVez, string? codigo, CancellationToken ct, string? foraDoSistema = null)
    {
        void Marcar(Agendamento x)
        {
            if (foraDoSistema is null)
            {
                x.MarcarAtendido(Autor, Agora);
                Auditar("recepcao.atendido", nameof(Agendamento), x.Id, $"Atendido às {Agora:HH\\:mm}");
                return;
            }

            x.MarcarAtendidoForaDoSistema(Autor, Agora, Hoje);
            Auditar("recepcao.atendido-fora-do-sistema", nameof(Agendamento), x.Id,
                $"Atendimento de {x.Data:dd/MM/yyyy} às {x.Inicio:HH\\:mm} feito fora do sistema: marcado como atendido", foraDoSistema);
        }

        for (var tentativa = 1; ; tentativa++)
        {
            var a = await AgendamentoAsync(agendamentoId, ct).ConfigureAwait(false);
            if (primeiraVez)
            {
                // v111/v114: o particular que ainda não tem conta (fora do sistema, ou preço que chegou depois) ganha antes de marcar
                // atendido, porque depois de atendido nada mais lança sozinho.
                await ContaDoAgendamento.LancarSeFaltarSemSalvarAsync(Dados, a, Autor, Agora, Hoje, Trilha,
                    foraDoSistema is null ? "na conclusão, pelo preço vigente da tabela" : "no atendimento feito fora do sistema, pelo preço vigente da tabela", ct).ConfigureAwait(false);
                Marcar(a);
                await RepasseDaTroca.AbaterAsDevolucoesAnterioresAsync(Dados, a, Hoje, Autor, Agora, ct).ConfigureAwait(false);
                if (a.ConvenioId is null) await BaixarSessaoDoPacoteAsync(a, ct).ConfigureAwait(false); // idempotente: a da chegada não sai de novo
                await RetornoDoAtendimento.GerarSemSalvarAsync(Dados, a, Autor, Agora, ct).ConfigureAwait(false);
            }
            else if (a.Guia != GuiaDoAtendimento.Pendente)
            {
                throw new RegraVioladaException(a.Guia == GuiaDoAtendimento.Enviada
                    ? "A guia deste atendimento já foi criada: abra em Guias."
                    : "Este atendimento não tem guia pendente.", "guia");
            }
            else if (!string.IsNullOrWhiteSpace(codigo))
            {
                // v107: o faturamento completa o código que faltou (Convênios › Sem guia); fica no atendimento, com trilha, e vai na guia.
                a.InformarProcedimentoDaGuia(codigo);
                Auditar("recepcao.guia-codigo", nameof(Agendamento), a.Id, $"Código do procedimento {a.CodigoDoProcedimento} informado para a guia");
            }

            if (a.ConvenioId is null)
            {
                await Dados.SalvarAsync(ct).ConfigureAwait(false);
                return new AtendimentoConcluido(a.Guia, null);
            }

            var daGuia = await GuiaAoConcluir.TentarSemSalvarAsync(Dados, a, Autor, Agora, "pela recepção", ct).ConfigureAwait(false);
            if (daGuia.Guia is { } guia)
            {
                Auditar("recepcao.guia-enviada", nameof(Agendamento), a.Id, $"Rascunho da guia {guia.Numero} enviado ao faturamento");
            }
            else if (daGuia.Motivo is { } motivoDaRecusa)
            {
                Auditar("recepcao.guia-pendente", nameof(Agendamento), a.Id, "Guia pendente para o faturamento", motivoDaRecusa);
            }

            try
            {
                await Dados.SalvarAsync(ct).ConfigureAwait(false);
                return new AtendimentoConcluido(a.Guia, a.MotivoDaGuiaPendente);
            }
            catch (RegistroRepetidoException) when (tentativa < Tentativas)
            {
                // Outra guia pegou o mesmo número no mesmo instante: refaz desde a leitura.
                Dados.Descartar();
            }
            catch (RegistroRepetidoException)
            {
                // Compensação: o atendimento não some. Grava só ele, com a guia pendente, para o faturamento.
                Dados.Descartar();
                var sozinho = await AgendamentoAsync(agendamentoId, ct).ConfigureAwait(false);
                if (primeiraVez)
                {
                    Marcar(sozinho);
                    await RepasseDaTroca.AbaterAsDevolucoesAnterioresAsync(Dados, sozinho, Hoje, Autor, Agora, ct).ConfigureAwait(false);
                    await RetornoDoAtendimento.GerarSemSalvarAsync(Dados, sozinho, Autor, Agora, ct).ConfigureAwait(false);
                }

                const string motivo = "O número da guia não pôde ser reservado agora (muitas guias ao mesmo tempo). Crie a guia de novo.";
                sozinho.MarcarGuiaPendente(motivo);
                Auditar("recepcao.guia-pendente", nameof(Agendamento), sozinho.Id, "Guia pendente para o faturamento", motivo);
                await Dados.SalvarAsync(ct).ConfigureAwait(false);
                return new AtendimentoConcluido(sozinho.Guia, sozinho.MotivoDaGuiaPendente);
            }
        }
    }

    private Task<Agendamento> AgendamentoAsync(Guid id, CancellationToken ct) =>
        ObterAsync(Dados.Consultar<Agendamento>().Where(a => a.Id == id), "Agendamento não encontrado: recarregue a tela.", null, ct);
}
