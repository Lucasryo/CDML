using System.Linq.Expressions;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Acesso;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Cadastros.Profissionais;

/// <summary>v111: a tabela do que passa (e do que não passa) na junção de dois cadastros do mesmo profissional.</summary>
public sealed partial class ServicoDeProfissionaisDuplicados
{
    /// <summary>Uma tabela que aponta para o profissional: como achar o que é do que sai e como passar para o que fica.</summary>
    public sealed record Passagem(Type Tipo, string OQue, Func<IDadosDoFinanceiro, Guid, CancellationToken, Task<int>> Contar,
        Func<IDadosDoFinanceiro, Guid, Guid, CancellationToken, Task<int>> Passar);

    private static Passagem De<T>(string oQue, Func<Guid, Expression<Func<T, bool>>> doQueSai, Action<T, Guid, Guid> passar)
        where T : class => new(typeof(T), oQue,
        (d, sai, ct) => d.ContarAsync(d.Ler<T>().Where(doQueSai(sai)), ct),
        async (d, sai, fica, ct) =>
        {
            var lista = await d.ListarAsync(d.Consultar<T>().Where(doQueSai(sai)), ct).ConfigureAwait(false);
            lista.ForEach(x => passar(x, sai, fica));
            return lista.Count;
        });

    /// <summary>
    /// Tudo o que passa sempre. O teste <c>JuntarProfissionaisTests</c> confere, por reflexão, que toda entidade do domínio com
    /// "ProfissionalId" está aqui, em <see cref="PassamSeOQueFicaNaoTem"/> ou em <see cref="NaoPassam"/>: tabela nova não fica para trás.
    /// </summary>
    public static IReadOnlyList<Passagem> Passagens { get; } =
    [
        De<Agendamento>("agendamentos", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<SerieDeAgendamentos>("séries de agendamentos", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<BloqueioDaAgenda>("bloqueios da agenda", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<ImprevistoDoProfissional>("imprevistos", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<PresencaDoProfissional>("presenças", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<PedidoDeEspera>("pedidos na lista de espera", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<OfertaDeVaga>("ofertas de vaga", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<RetornoDevido>("retornos devidos", s => x => x.ProfissionalId == s || x.PedidoPorProfissionalId == s, (x, s, f) => x.TransferirProfissional(s, f)),
        De<Recado>("recados", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<DocumentoParaEntregar>("documentos para entregar", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<RegraDeRetencao>("regras de retenção", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<MensagemDeWhatsApp>("mensagens de WhatsApp", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<PedidoDeAgendamento>("pedidos do portal", s => x => x.ProfissionalId == s || x.ProfissionalPropostoId == s, (x, s, f) => x.TransferirProfissional(s, f)),
        De<AtendimentoClinico>("atendimentos", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<TriagemDoAtendimento>("triagens antigas", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<DocumentoClinico>("documentos clínicos", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<DocumentoImportado>("documentos importados", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<Prescricao>("prescrições", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<PedidoDeExame>("pedidos de exame", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<AchadoPorRegiao>("achados do mapa do corpo", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<AdendoAoExamePorRegiao>("adendos do mapa do corpo", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<ModeloDePrescricao>("modelos de prescrição", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<ModeloDeTexto>("modelos de texto", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<ModeloDeFicha>("modelos de ficha", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<KitDeDiagnostico>("kits por diagnóstico", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<AvaliacaoDaConsulta>("avaliações da consulta", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<FechamentoDeRepasse>("fechamentos de repasse", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<AjusteDeRepasse>("ajustes de repasse", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
    ];

    /// <summary>Preço e repasse: só passam se o cadastro que fica não tem os dele (os do que fica nunca são sobrescritos).</summary>
    public static IReadOnlyList<Passagem> PassamSeOQueFicaNaoTem { get; } =
    [
        De<PrecoDoParticular>("preços do particular", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
        De<RegraDeRepasse>("regras de repasse", s => x => x.ProfissionalId == s, (x, _, f) => x.TransferirProfissional(f)),
    ];

    /// <summary>O que tem "ProfissionalId" e não passa, pelo nome da entidade, com o porquê (o teste de reflexão lê esta lista).</summary>
    public static IReadOnlyDictionary<string, string> NaoPassam { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [nameof(Guia)] = "Na guia, o ProfissionalId é a contraparte do repasse, não o cadastro do profissional: a guia fica como a operadora recebeu.",
        [nameof(CidFavorito)] = "Passa por regra própria: o CID que o cadastro que fica já tem não se repete (índice único).",
        [nameof(AtalhoDeTexto)] = "Passa por regra própria: o atalho que o cadastro que fica já tem não se repete (índice único); vale o dele.",
        // O nome vai montado: nenhuma regra da aplicação cita o cadastro que saiu na v95 (SemEspecialidadeNasRegrasTests).
        ["ProfissionalDa" + "Especialidade"] = "A ligação antiga com a função que saiu do sistema na v95 fica como histórico (o Id é parte da chave).",
    };
}
