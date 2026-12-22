using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;
using CDML.Testes.Acesso.Apoio;
using CDML.Testes.Telas.Apoio;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v98-2, item 4 (dono, 30/11/2026): a recepção e o médico se atualizam sozinhos, por EVENTO no servidor, sem reler o banco em
/// laço. Sobre o registro de verdade (o do Program.cs) e um PostgreSQL de teste: o banco avisa o dia e o profissional de cada
/// agendamento gravado (no remarcar, os dois dias; numa transação, só depois do commit; no rollback, nada), e a Recepção do dia
/// aberta mostra o paciente que OUTRA pessoa marcou, sem ninguém clicar. Esperas por sinal (lição 34). Dados fictícios.
/// </summary>
[Collection(SemParalelo.Nome)]
public sealed class AgendaPorEventoTests
{
    private static readonly TimeSpan Prazo = TimeSpan.FromSeconds(30);

    private static async Task<(Guid Profissional, Guid Paciente)> SemearAsync(TelasSobreOBanco t, string nome)
    {
        (await CDML.Web.Implantacao.ComandosDoSemeador.SemearAsync(t.ConfiguracaoDoSemeador(), ["--confirmar", CDML.Web.Implantacao.SemeadorFicticio.PalavraDeConfirmacao],
            TextWriter.Null, TextWriter.Null)).Should().Be(0);
        await using var banco = t.Banco.NovoContexto();
        var profissional = await banco.Set<ProfissionalDaClinica>().AsNoTracking().Where(p => p.Ativo).Select(p => p.Id).FirstAsync();
        using var escopo = t.Services.CreateScope();
        var paciente = await escopo.ServiceProvider.GetRequiredService<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente(nome, null, new DateOnly(1979, 5, 6),
            null, SexoDoPaciente.NaoInformado, "(11) 90000-0444", null, null, null, false, false, false, null, null, null, null, null, null, false));
        paciente.Sucesso.Should().BeTrue(paciente.Mensagem);
        return (profissional, paciente.Valor);
    }

    /// <summary>Espera o próximo aviso que atenda a condição (por sinal, nunca por tempo).</summary>
    private static Task<IReadOnlyCollection<MudancaNaAgenda>> ProximoAviso(AvisosDaAgenda avisos, Func<IReadOnlyCollection<MudancaNaAgenda>, bool> condicao)
    {
        var chegou = new TaskCompletionSource<IReadOnlyCollection<MudancaNaAgenda>>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Ouvir(IReadOnlyCollection<MudancaNaAgenda> m)
        {
            if (!condicao(m)) return;
            avisos.Mudou -= Ouvir;
            chegou.TrySetResult(m);
        }

        avisos.Mudou += Ouvir;
        return chegou.Task;
    }

    [FatoComPostgres]
    public async Task O_banco_avisa_o_dia_marcado_os_dois_dias_do_remarcar_e_so_depois_do_commit()
    {
        // Relógio parado (12/11/2026) e dia útil fixo: com "hoje + 10" o teste caía quando o dia era feriado (22/12 + 10 = 01/01; lição 130).
        using var t = await TelasSobreOBanco.CriarAsync(s => s.AddSingleton<CDML.Aplicacao.Portas.IRelogio>(new RelogioParado()));
        var (prof, paciente) = await SemearAsync(t, "Paciente Exemplo Evento");
        var avisos = t.Services.GetRequiredService<AvisosDaAgenda>();
        var dia = new DateOnly(2026, 11, 24);
        using var escopo = t.Services.CreateScope();
        var agenda = escopo.ServiceProvider.GetRequiredService<IServicoDaAgenda>();

        var marcou = ProximoAviso(avisos, m => m.Contains(new MudancaNaAgenda(dia, prof)));
        var marcado = await agenda.MarcarAsync(new DadosDoAgendamento(paciente, prof, dia, new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null, Encaixe: true));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        await marcou.WaitAsync(Prazo);

        var remarcou = ProximoAviso(avisos, m => m.Contains(new MudancaNaAgenda(dia.AddDays(1), prof)));
        (await agenda.RemarcarAsync(marcado.Valor!.AgendamentoId, dia.AddDays(1), new TimeOnly(9, 0), true)).Sucesso.Should().BeTrue();
        (await remarcou.WaitAsync(Prazo)).Should().Contain(new MudancaNaAgenda(dia, prof), "o dia de antes também mudou (a vaga abriu)");

        // Numa transação: nada antes do commit; no rollback, nada.
        var recebidos = new List<IReadOnlyCollection<MudancaNaAgenda>>();
        void Contar(IReadOnlyCollection<MudancaNaAgenda> m) { lock (recebidos) recebidos.Add(m); }
        avisos.Mudou += Contar;
        try
        {
            // Cada transação num escopo novo (como cada operação da tela): a versão do agendamento é a do banco.
            async Task AlterarAsync(bool confirmar)
            {
                using var outro = t.Services.CreateScope();
                var banco = outro.ServiceProvider.GetRequiredService<CDML.Infraestrutura.Persistencia.BancoCdml>();
                var ag = await banco.Set<Agendamento>().FirstAsync(a => a.Id == marcado.Valor.AgendamentoId);
                await using var tx = await banco.Database.BeginTransactionAsync();
                banco.Entry(ag).State = EntityState.Modified;
                await banco.SaveChangesAsync();
                lock (recebidos) recebidos.Should().BeEmpty("dentro da transação, o aviso espera o commit");
                if (confirmar) await tx.CommitAsync();
                else await tx.RollbackAsync();
            }

            await AlterarAsync(confirmar: false);
            lock (recebidos) recebidos.Should().BeEmpty("no rollback, nada mudou");
            var commit = ProximoAviso(avisos, m => m.Contains(new MudancaNaAgenda(dia.AddDays(1), prof)));
            await AlterarAsync(confirmar: true);

            await commit.WaitAsync(Prazo);
        }
        finally
        {
            avisos.Mudou -= Contar;
        }
    }

    [FatoComPostgres]
    public async Task A_recepcao_do_dia_aberta_mostra_quem_outra_pessoa_marcou_sem_clicar()
    {
        // Relógio parado (12/11/2026, 10h): o encaixe das 22h nunca "já passou", seja qual for a hora do CI (v100, CI às 21h59).
        using var t = await TelasSobreOBanco.CriarAsync(s => s.AddSingleton<CDML.Aplicacao.Portas.IRelogio>(new RelogioParado()));
        var (prof, paciente) = await SemearAsync(t, "Paciente Exemplo Chegou Por Evento");
        var r = t.RenderComponent<RecepcaoDoDia>();
        r.WaitForElement("[data-fila-lida]", Prazo);
        r.Markup.Should().NotContain("Paciente Exemplo Chegou Por Evento");

        // Outra pessoa (outro escopo, como outro computador) marca para hoje.
        using (var outro = t.Services.CreateScope())
        {
            var hoje = outro.ServiceProvider.GetRequiredService<CDML.Aplicacao.Portas.IRelogio>().Hoje;
            var marcado = await outro.ServiceProvider.GetRequiredService<IServicoDaAgenda>().MarcarAsync(
                new DadosDoAgendamento(paciente, prof, hoje, new TimeOnly(22, 0), TipoDeAgendamento.Consulta, null, Encaixe: true));
            marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        }

        r.WaitForAssertion(() => r.Markup.Should().Contain("Paciente Exemplo Chegou Por Evento"), Prazo);
    }

    /// <summary>
    /// Revisão da Qualidade do 4f51ddab: o recebimento no balcão (e o estorno, que muda o mesmo registro) e o pedido do portal também
    /// avisam: o "Pago" e o "a receber" da recepção, e a vaga reservada, mudam sem nenhum agendamento mudar.
    /// </summary>
    [FatoComPostgres]
    public async Task O_recebimento_e_o_pedido_do_portal_tambem_avisam_o_dia_do_atendimento()
    {
        using var t = await TelasSobreOBanco.CriarAsync();
        var (prof, paciente) = await SemearAsync(t, "Paciente Exemplo Recebimento");
        var avisos = t.Services.GetRequiredService<AvisosDaAgenda>();
        using var escopo = t.Services.CreateScope();
        var banco = escopo.ServiceProvider.GetRequiredService<CDML.Infraestrutura.Persistencia.BancoCdml>();

        var recebimento = await banco.Set<RecebimentoNoBalcao>().FirstOrDefaultAsync();
        recebimento.Should().NotBeNull("o semeador fictício recebe no balcão");
        var doRecebimento = await banco.Set<Agendamento>().AsNoTracking().Where(a => a.Id == recebimento!.AgendamentoId).Select(a => a.ProfissionalId).FirstAsync();
        var recebeu = ProximoAviso(avisos, m => m.Contains(new MudancaNaAgenda(recebimento!.Data, doRecebimento)));
        banco.Entry(recebimento!).State = EntityState.Modified;   // como o estorno: o mesmo registro muda
        await banco.SaveChangesAsync();
        await recebeu.WaitAsync(Prazo);

        var dia = DateOnly.FromDateTime(DateTime.Today).AddDays(12);
        var pediu = ProximoAviso(avisos, m => m.Contains(new MudancaNaAgenda(dia, prof)));
        banco.Add(CDML.Dominio.Portal.PedidoDeAgendamento.Criar(paciente, prof, TipoDeAgendamento.Consulta, dia, new TimeOnly(9, 0), 30, 24, "Portal do paciente",
            DateTimeOffset.Now));
        await banco.SaveChangesAsync();
        await pediu.WaitAsync(Prazo);
    }
}
