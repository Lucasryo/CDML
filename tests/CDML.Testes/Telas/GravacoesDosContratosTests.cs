using System.Reflection;
using CDML.Web.Ligacoes;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// Nota da Qualidade (v98): o PorOperacao.Grava só reconhecia Task e Task&lt;Resultado…&gt;. Uma gravação que devolvesse Task&lt;Guid&gt; ou
/// Task&lt;bool&gt; seria tratada como leitura. A lista é explícita: todo método de contrato de tela com verbo de gravação no nome precisa
/// cair no Grava (pelo tipo de retorno ou pelo [Grava]).
/// </summary>
public class GravacoesDosContratosTests
{
    private static readonly string[] VerbosDeGravacao =
    [
        "Salvar", "Registrar", "Criar", "Gravar", "Marcar", "Cancelar", "Enviar", "Excluir", "Remover", "Definir", "Lancar", "Estornar",
        "Desfazer", "Confirmar", "Alterar", "Incluir", "Encerrar", "Fechar", "Ligar", "Desligar", "Ativar", "Desativar", "Importar",
        "Receber", "Pagar", "Baixar", "Atualizar", "Mudar", "Juntar", "Vincular", "Desvincular", "Aprovar", "Recusar", "Aceitar",
        "Resolver", "Gerar", "Propor",   // revisão da Qualidade do 497ccb75
    ];

    /// <summary>A lista explícita das LEITURAS com verbo que parece gravação (cada uma conferida à mão).</summary>
    private static readonly string[] LeiturasConferidas =
    [
        "INotasFiscaisNaTela.BaixarAsync",   // baixa o arquivo (download do XML ou do PDF), não dá baixa em nada
        "IDmedNaTela.GerarAsync",   // gera o arquivo da DMED; não muda nenhum número do menu
        "IExportacaoNaTela.GerarAsync",   // gera o pacote da exportação
        "IDadosDoPacienteNaTela.GerarAsync",   // gera o pacote dos dados do paciente (LGPD)
        "IMesaNaTela.ProporRemarcacaoAsync",   // só calcula a proposta (Ler); quem grava é o RemarcarEmLoteAsync
    ];

    private static IEnumerable<MethodInfo> MetodosDosContratos() =>
        typeof(PorOperacao).Assembly.GetTypes()
            .Where(t => t.IsInterface && t.IsPublic && (t.Namespace?.StartsWith("CDML.Web", StringComparison.Ordinal) ?? false))
            .SelectMany(t => t.GetMethods())
            .Where(m => typeof(Task).IsAssignableFrom(m.ReturnType));

    internal static bool Grava(MethodInfo m) =>
        (bool)typeof(OperacaoNoProprioEscopo<IDisposable, Ligado>).GetMethod("Grava", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [m])!;

    [Fact]
    public void Todo_metodo_com_verbo_de_gravacao_e_tratado_como_gravacao()
    {
        var soltos = MetodosDosContratos()
            .Where(m => VerbosDeGravacao.Any(v => m.Name.StartsWith(v, StringComparison.Ordinal)) && !Grava(m)
                && !LeiturasConferidas.Contains($"{m.DeclaringType!.Name}.{m.Name}"))
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name} ({m.ReturnType.Name})")
            .ToList();
        soltos.Should().BeEmpty("método que grava e devolve um dado leva [Grava] no contrato");
    }

    [Fact]
    public void O_atributo_Grava_faz_o_metodo_contar_como_gravacao()
    {
        Grava(typeof(IContratoDeTeste).GetMethod(nameof(IContratoDeTeste.CriarAsync))!).Should().BeTrue();
        Grava(typeof(IContratoDeTeste).GetMethod(nameof(IContratoDeTeste.LerAsync))!).Should().BeFalse("a leitura devolve o dado, sem [Grava]");
    }

    public interface IContratoDeTeste
    {
        [Grava]
        Task<Guid> CriarAsync();

        Task<Guid> LerAsync();
    }

    public sealed class Ligado : IDisposable
    {
        public void Dispose()
        {
        }
    }
}
