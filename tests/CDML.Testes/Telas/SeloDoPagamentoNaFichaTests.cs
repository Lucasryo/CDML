using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Ficha do paciente › Atendimentos (pedido do Chefe, 20/11): cada atendimento particular leva o MESMO selo da Agenda e da
/// Recepção do dia ("Pago · forma", "A receber R$ X", "Cobrar R$ X", "Saiu sem pagar"), pela mesma leitura e o mesmo rótulo
/// (RotulosDaRecepcao.Pagamento); o convênio fica sem valor. Prévia com dados fictícios.
/// </summary>
public class SeloDoPagamentoNaFichaTests : ContextoDasTelas
{
    [Fact]
    public async Task O_atendimento_particular_de_hoje_tem_o_selo_da_agenda_e_o_convenio_fica_sem()
    {
        var verComo = Services.GetRequiredService<CDML.Web.Previa.VerComoNaPrevia>();
        var consultorio = Services.GetRequiredService<IConsultorioNaTela>();
        var agenda = Services.GetRequiredService<IAgendaNaTela>();
        verComo.Escolher(CDML.Web.Previa.UsuarioDaPrevia.IdFixo, "profissional").Should().BeTrue();   // quem atende é o profissional
        var fila = await consultorio.FilaAsync();
        // Um atendimento por vez: o particular que está aguardando.
        var linha = fila.Linhas.First(l => l.Situacao == CDML.Dominio.Consultorio.SituacaoDoAtendimentoClinico.Aguardando && l.Particular);
        var iniciado = await consultorio.IniciarAsync(linha.AgendamentoId);
        iniciado.Ok.Should().BeTrue(iniciado.Mensagem);
        verComo.Escolher(CDML.Web.Previa.UsuarioDaPrevia.IdFixo, "master").Should().BeTrue();   // a ficha vista pela gestão (o Master não atende)
        var horarios = (await agenda.DoPacienteAsync(linha.PacienteId)).ToDictionary(h => h.AgendamentoId);
        Services.GetRequiredService<NavigationManager>().NavigateTo($"pacientes/{linha.PacienteId}?aba=atendimentos");
        var t = RenderComponent<FichaCompleta>(x => x.Add(f => f.Id, linha.PacienteId));
        Esperar(t, () => t.FindAll($"[data-atendimento='{linha.AgendamentoId}'] [data-pagamento]").Count == 1);
        var selo = t.Find($"[data-atendimento='{linha.AgendamentoId}'] [data-pagamento]").GetAttribute("data-pagamento");
        selo.Should().Be(RotulosDaRecepcao.Pagamento(horarios[linha.AgendamentoId])?.Texto, "o mesmo selo da Agenda (RotulosDaRecepcao.Pagamento)");

        // O convênio fica sem valor: nenhum atendimento de convênio do paciente leva selo.
        foreach (var conv in horarios.Values.Where(h => !h.Particular))
        {
            t.FindAll($"[data-atendimento='{conv.AgendamentoId}'] [data-pagamento]").Should().BeEmpty("convênio sem valor");
        }

    }
}
