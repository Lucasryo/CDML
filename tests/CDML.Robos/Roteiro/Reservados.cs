using CDML.Robos.Apoio;
using CDML.Web.Previa;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Lição 65 do CI (v112): a prévia é uma só para todos os robôs do job. O robô que GRAVA na Recepção do dia usa o paciente
/// reservado dele (semeado em <see cref="RecepcaoDaPrevia.ReservadosDosRobos"/>, com horário de hoje sempre já passado), achado
/// pelo NOME, nunca por <c>.First</c>/<c>.Last</c>; os robôs que escolhem "o primeiro que serve" tiram os reservados da escolha
/// com <see cref="Marca"/>. Um paciente por robô que grava: ao acrescentar um, ponha o nome lá e a constante aqui.
/// </summary>
internal static class Reservados
{
    /// <summary>O pedaço comum dos nomes reservados, para o <c>HasNotText</c> de quem escolhe uma linha qualquer.</summary>
    public const string Marca = RecepcaoDaPrevia.MarcaDosReservados;

    /// <summary>DesfazerFaltaTests: registra a falta e desfaz (a linha volta como estava).</summary>
    public static string DoDesfazerFalta => RecepcaoDaPrevia.ReservadosDosRobos[0];

    /// <summary>CorrecoesDoGerenteTests no computador: a correção vai até o fim (fica atendido).</summary>
    public static string DaCorrecaoQueGrava => RecepcaoDaPrevia.ReservadosDosRobos[1];

    /// <summary>CorrecoesDoGerenteTests no notebook e no celular: abre a correção e fecha sem gravar.</summary>
    public static string DaCorrecaoQueSoAbre => RecepcaoDaPrevia.ReservadosDosRobos[2];

    /// <summary>TrocarFormaDoAtendimentoTests: no computador troca a forma e volta ao particular; nas outras larguras abre e fecha.</summary>
    public static string DaTrocaDeForma => RecepcaoDaPrevia.ReservadosDosRobos[3];
    /// <summary>TrocaComPagoTests: recebe o particular e troca para o convênio sem guia. Um por largura.</summary>
    public static string DaTrocaComPago(int largura) => RecepcaoDaPrevia.ReservadosDosRobos[largura >= 1366 ? 8 : 9];

    /// <summary>VaiPorDaV114Tests: troca a forma na chegada (sem registrar a chegada) e devolve ao particular. Um por largura.</summary>
    public static string DoVaiPor(int largura) => RecepcaoDaPrevia.ReservadosDosRobos[largura switch { >= 1680 => 7, >= 1366 => 4, >= 1024 => 5, _ => 6 }];

    /// <summary>PagamentosDoBalcaoV117Tests (v117, teste intensivo de pagamentos): um paciente por caso, todos no computador.</summary>
    public static string DoDivididoEmTres => RecepcaoDaPrevia.ReservadosDosRobos[10];

    /// <summary>PagamentosDoBalcaoV117Tests: a Recepção pede a devolução e o Gerente devolve parte (defeito Q2).</summary>
    public static string DoPedidoDeDevolucao => RecepcaoDaPrevia.ReservadosDosRobos[11];

    /// <summary>PagamentosDoBalcaoV117Tests: devolver no crédito mais do que entrou no crédito é recusado (defeito Q7).</summary>
    public static string DaDevolucaoNoCredito => RecepcaoDaPrevia.ReservadosDosRobos[12];

    /// <summary>
    /// A linha do reservado na Recepção do dia, pelo nome. O horário dele já passou a qualquer hora: sem o "Faltou" na linha, é
    /// defeito (ou outro robô gravou no paciente que não é dele), e o robô reprova aqui em vez de sair mais cedo.
    /// </summary>
    public static async Task<ILocator> LinhaQuePassouDoHorarioAsync(Sessao s, string nome)
    {
        var p = s.Pagina;
        var linha = p.Locator("[data-linha]").Filter(new() { Has = p.Locator("[data-paciente]", new() { HasTextString = nome }) });
        await Expect(linha).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        await Expect(linha.Locator("[data-acao-rapida=falta]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        return linha;
    }
}
