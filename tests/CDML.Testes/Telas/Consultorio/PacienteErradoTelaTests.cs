using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// v118 (A7): "Lançado no paciente errado" no atendimento finalizado, pela tela (prévia, dados fictícios). A ação só aparece no
/// finalizado de quem atendeu; o diálogo pede motivo e uma escolha explícita (paciente certo ou "Não copiar"), avisa dos documentos
/// emitidos e, confirmado, a tela mostra a marca, sem o texto e sem o formulário de adendo.
/// </summary>
public class PacienteErradoTelaTests : ContextoDasTelas
{
    public PacienteErradoTelaTests() => VerComoProfissional();

    private IConsultorioNaTela Servico => Services.GetRequiredService<IConsultorioNaTela>();

    private async Task<(Guid Errado, Guid Certo, string PacienteCerto)> DoisAtendimentosAsync()
    {
        var fila = await Servico.FilaAsync();
        var aguardando = fila.Linhas.Where(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando).ToList();
        var primeiro = aguardando[0];
        var segundo = aguardando.First(l => l.PacienteId != primeiro.PacienteId);
        var errado = (await Servico.IniciarAsync(primeiro.AgendamentoId)).Id!.Value;
        (await Servico.FinalizarAsync(errado, new EvolucaoInformada(null, null, null, "Evolução fictícia no paciente errado.", null))).Resultado.Ok.Should().BeTrue();
        var certo = (await Servico.IniciarAsync(segundo.AgendamentoId)).Id!.Value;
        return (errado, certo, segundo.Paciente);
    }

    [Fact]
    public async Task O_medico_marca_o_registro_no_paciente_errado_com_motivo_e_copia_e_a_tela_mostra_a_marca()
    {
        var (errado, certo, pacienteCerto) = await DoisAtendimentosAsync();
        var aberto = RenderComponent<Atendimento>(p => p.Add(a => a.Id, certo));
        Esperar(aberto, () => aberto.FindAll("[data-campo-evolucao]").Count == 1);
        aberto.FindAll("[data-acao=paciente-errado]").Should().BeEmpty("no atendimento aberto a correção é escrever");

        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, errado));
        Esperar(t, () => t.FindAll("[data-acao=paciente-errado]").Count == 1);
        t.FindAll("[data-form-adendo]").Should().ContainSingle();
        NaFila(t, () => t.Find("[data-acao=paciente-errado]").Click());
        Esperar(t, () => t.FindAll("[data-destino-da-copia]").Count == 1);
        t.Find("[data-aviso-documentos]").TextContent.Should().Contain("cancele cada um em Documentos");
        t.Find("[data-destino-da-copia]").TextContent.Should().Contain("Não copiar").And.Contain(pacienteCerto);

        // Sem motivo: o campo marca o erro e nada muda.
        NaFila(t, () => t.Find("#pe-destino").Change(certo.ToString()));
        NaFila(t, () => t.Find("[data-acao=confirmar-paciente-errado]").Click());
        Esperar(t, () => t.FindAll("#pe-motivo[aria-invalid=true]").Count == 1);
        t.FindAll("[data-paciente-errado]").Should().BeEmpty();

        NaFila(t, () => t.Find("#pe-motivo").Input("Abri a ficha do paciente anterior."));
        NaFila(t, () => t.Find("#pe-motivo").Change("Abri a ficha do paciente anterior."));
        NaFila(t, () => t.Find("[data-acao=confirmar-paciente-errado]").Click());
        Esperar(t, () => t.FindAll("[data-paciente-errado]").Count == 1);
        t.Find("[data-paciente-errado]").TextContent.Should().Contain("Motivo: Abri a ficha do paciente anterior.");
        t.Find("[data-evolucao-lida]").TextContent.Should().Be("Sem evolução escrita.", "o texto saiu deste prontuário");
        t.FindAll("[data-form-adendo]").Should().BeEmpty("no registro retirado não se escreve adendo");
        t.FindAll("[data-acao=paciente-errado]").Should().BeEmpty("marcar duas vezes não existe");

        (await Servico.AtendimentoAsync(certo))!.Evolucao.Should().Contain("Evolução fictícia no paciente errado.", "a cópia foi para o paciente certo");
    }

    [Fact]
    public async Task Com_paciente_para_escolher_a_escolha_e_explicita()
    {
        var (errado, _, _) = await DoisAtendimentosAsync();
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, errado));
        Esperar(t, () => t.FindAll("[data-acao=paciente-errado]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=paciente-errado]").Click());
        Esperar(t, () => t.FindAll("[data-destino-da-copia]").Count == 1);
        NaFila(t, () => t.Find("#pe-motivo").Change("Engano de ficha."));
        NaFila(t, () => t.Find("[data-acao=confirmar-paciente-errado]").Click());
        Esperar(t, () => t.FindAll("#pe-destino[aria-invalid=true]").Count == 1);
        t.FindAll("[data-paciente-errado]").Should().BeEmpty("sem escolher o destino, nada é gravado");
        (await Servico.AtendimentoAsync(errado))!.PacienteErrado.Should().BeNull();
    }
}
