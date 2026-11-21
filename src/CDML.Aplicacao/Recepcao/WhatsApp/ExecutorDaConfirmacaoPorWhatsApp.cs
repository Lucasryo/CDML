using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao.WhatsApp;

/// <summary>O que uma rodada fez (para o registro do servidor; nenhum dado de paciente).</summary>
/// <param name="PorQueNada">Por que nada foi enviado nesta rodada (desligado, fora da janela, dia não útil…); nulo se rodou.</param>
public sealed record ResumoDaConfirmacao(int Enviadas, int SoEmArquivo, int Recusadas, int SemConfirmacao, int Interrompidas, string? PorQueNada);

/// <summary>
/// A confirmação automática por WhatsApp, rodada pela tarefa em segundo plano. Não há pessoa logada: a trilha assina
/// "Sistema (automático)". Quem recebe e quando é <see cref="RegraDaConfirmacaoPorWhatsApp"/>; o envio, <see cref="EntregaDoWhatsApp"/>.
/// <para>Nada sai se: o modo é desligado ou falta configurar; a clínica não ligou a confirmação; hoje não é dia útil; está fora
/// da janela (antes da hora escolhida ou depois das 20h); falta o nome da clínica (vai na mensagem).</para>
/// </summary>
public sealed class ExecutorDaConfirmacaoPorWhatsApp(IDadosDoFinanceiro dados, IEnvioDeWhatsApp envio, ICalendarioDeDiasUteis calendario, IRelogio relogio)
{
    public const int MensagensPorRodada = 100;

    public async Task<ResumoDaConfirmacao> ExecutarAsync(CancellationToken ct = default)
    {
        var interrompidas = await DarComoSemConfirmacaoAsync(ct).ConfigureAwait(false);
        if (envio.Modo == ModoDoEnvioDeWhatsApp.Desligado || !envio.Configurado)
        {
            return Nada(interrompidas, "O WhatsApp está desligado ou falta configurar no servidor.");
        }

        var config = await dados.PrimeiroAsync(dados.Ler<ConfiguracaoDoWhatsApp>().Where(c => c.Id == ConfiguracaoDoWhatsApp.IdUnico), ct).ConfigureAwait(false)
            ?? ConfiguracaoDoWhatsApp.Padrao();
        if (!config.ConfirmacaoLigada)
        {
            return Nada(interrompidas, "A clínica não ligou a confirmação automática.");
        }

        var hoje = relogio.Hoje;
        var agoraNaClinica = relogio.Agora.DateTime;
        (DateOnly De, DateOnly Ate) dias;
        if (config.HorasDeAntecedencia is { } horas)
        {
            // "N horas antes" (dono, 21/11/2026): vale todo dia, só dentro do horário de mandar mensagem; cada horário entra quando
            // faltam N horas ou menos (o filtro fino é por horário, mais abaixo).
            if (!RegraDaConfirmacaoPorWhatsApp.NoHorarioDeMensagem(TimeOnly.FromDateTime(agoraNaClinica)))
            {
                return Nada(interrompidas, "Fora do horário de mandar mensagem.");
            }

            dias = (hoje, hoje.AddDays(horas / 24 + 1));
        }
        else
        {
            if (RegraDaConfirmacaoPorWhatsApp.DiasAConfirmar(hoje, calendario.EhDiaUtil, calendario.ProximoDiaUtil) is not { } doDiaUtil)
            {
                return Nada(interrompidas, "Hoje não é dia útil.");
            }

            if (!RegraDaConfirmacaoPorWhatsApp.NaJanela(TimeOnly.FromDateTime(agoraNaClinica), config.HoraDaConfirmacao))
            {
                return Nada(interrompidas, "Fora da janela de envio.");
            }

            dias = doDiaUtil;
        }

        var clinica = await NomeDaClinicaAsync(dados, ct).ConfigureAwait(false);
        if (clinica is null)
        {
            return Nada(interrompidas, "Falta o nome da clínica (Integrações › Dados da clínica): ele vai na mensagem.");
        }

        var (de, ate) = dias;
        var candidatos = await dados.ListarAsync(
            from a in dados.Ler<Agendamento>().Where(a => a.Situacao == SituacaoDoAgendamento.Agendado && a.Data >= de && a.Data <= ate)
            join c in dados.Ler<Contraparte>() on a.PacienteId equals c.Id
            join f in dados.Ler<Paciente>() on a.PacienteId equals f.Id into fichas
            from f in fichas.DefaultIfEmpty()
            join p in dados.Ler<ProfissionalDaClinica>() on a.ProfissionalId equals p.Id
            orderby a.Data, a.Inicio
            select new { a.Id, a.PacienteId, a.ProfissionalId, a.Data, a.Inicio, a.Situacao, c.Nome, NomeSocial = f == null ? null : f.NomeSocial, c.Telefone,
                ConsenteWhatsApp = c.Consentimento.WhatsApp, Profissional = p.Nome }, ct).ConfigureAwait(false);
        if (candidatos.Count == 0)
        {
            return new ResumoDaConfirmacao(0, 0, 0, 0, interrompidas, null);
        }

        var ids = candidatos.Select(c => c.Id).ToList();
        var jaFeitas = (await dados.ListarAsync(dados.Ler<MensagemDeWhatsApp>()
            .Where(m => m.Finalidade == FinalidadeDaMensagem.ConfirmacaoDeHorario && m.AgendamentoId != null && ids.Contains(m.AgendamentoId.Value))
            .Select(m => m.ChaveDeIdempotencia), ct).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);

        var entrega = new EntregaDoWhatsApp(dados, envio, relogio);
        var modelo = envio.NomeDoModelo(FinalidadeDaMensagem.ConfirmacaoDeHorario);
        int enviadas = 0, arquivo = 0, recusadas = 0, semConfirmacao = 0, tentadas = 0;
        foreach (var c in candidatos)
        {
            if (tentadas >= MensagensPorRodada)
            {
                break;
            }

            var chave = RegraDaConfirmacaoPorWhatsApp.Chave(c.Id, c.Data, c.Inicio);
            if (jaFeitas.Contains(chave) || RegraDaConfirmacaoPorWhatsApp.QuemRecebe(c.Situacao, c.ConsenteWhatsApp, c.Telefone) != MotivoSemWhatsApp.Nenhum
                || (config.HorasDeAntecedencia is { } antecedencia && !RegraDaConfirmacaoPorWhatsApp.NaAntecedencia(agoraNaClinica, c.Data, c.Inicio, antecedencia)))
            {
                continue;
            }

            tentadas++;
            var para = TelefoneCelular.Normalizar(c.Telefone)!;
            var horario = new HorarioNaMensagem(RegraDaConfirmacaoPorWhatsApp.PrimeiroNome(Paciente.NomeParaChamar(c.Nome, c.NomeSocial)), clinica, c.Profissional, c.Data, c.Inicio);
            var mensagem = MensagemDeWhatsApp.Preparar(FinalidadeDaMensagem.ConfirmacaoDeHorario, chave, modelo, para, c.Id, c.PacienteId, c.ProfissionalId, null,
                c.Data, c.Inicio, Autor.Sistema, relogio.Agora);
            var feita = await entrega.EnviarAsync(mensagem, new PedidoDeWhatsApp(para, horario, chave), Autor.Sistema, "whatsapp.confirmacao", nameof(Agendamento), c.Id,
                $"Confirmação por WhatsApp do horário de {c.Data:dd/MM/yyyy} às {c.Inicio:HH\\:mm}", ct).ConfigureAwait(false);
            switch (feita?.Situacao)
            {
                case null:
                    break;
                case SituacaoDaMensagem.GravadaEmArquivo:
                    arquivo++;
                    break;
                case SituacaoDaMensagem.Falhou:
                    recusadas++;
                    break;
                case SituacaoDaMensagem.SemConfirmacao or SituacaoDaMensagem.Preparada:
                    semConfirmacao++;
                    break;
                default:
                    enviadas++;
                    break;
            }
        }

        return new ResumoDaConfirmacao(enviadas, arquivo, recusadas, semConfirmacao, interrompidas, null);
    }

    /// <summary>"Preparada" há mais que o prazo: o sistema caiu no meio. Vira "sem confirmação", com trilha; nunca é reenviada.</summary>
    private async Task<int> DarComoSemConfirmacaoAsync(CancellationToken ct)
    {
        var limite = relogio.Agora - EntregaDoWhatsApp.PrazoDoEnvio;
        var paradas = await dados.ListarAsync(dados.Consultar<MensagemDeWhatsApp>()
            .Where(m => m.Situacao == SituacaoDaMensagem.Preparada && m.CriadaEm < limite).Take(200), ct).ConfigureAwait(false);
        if (paradas.Count == 0)
        {
            return 0;
        }

        foreach (var m in paradas)
        {
            m.RegistrarSemConfirmacao("O envio foi interrompido no meio: não dá para saber se a mensagem saiu. O sistema não reenvia sozinho.");
            dados.Adicionar(RegistroDeAuditoria.Novo("whatsapp.interrompida", m.AgendamentoId is null ? nameof(MensagemDeWhatsApp) : nameof(Agendamento),
                m.AgendamentoId ?? m.Id, $"Mensagem de WhatsApp para {m.TelefoneMascarado} ficou sem confirmação (envio interrompido)", null, Autor.Sistema, relogio.Agora));
        }

        await dados.SalvarAsync(ct).ConfigureAwait(false);
        return paradas.Count;
    }

    internal static async Task<string?> NomeDaClinicaAsync(IDadosDoFinanceiro dados, CancellationToken ct)
    {
        var c = await dados.PrimeiroAsync(dados.Ler<ConfiguracaoDoFinanceiro>().Where(x => x.Id == ConfiguracaoDoFinanceiro.IdUnico)
            .Select(x => new { x.NomeDaClinica, x.RazaoSocial }), ct).ConfigureAwait(false);
        var nome = c?.NomeDaClinica ?? c?.RazaoSocial;
        return string.IsNullOrWhiteSpace(nome) ? null : nome.Trim();
    }

    private static ResumoDaConfirmacao Nada(int interrompidas, string porQue) => new(0, 0, 0, 0, interrompidas, porQue);
}
