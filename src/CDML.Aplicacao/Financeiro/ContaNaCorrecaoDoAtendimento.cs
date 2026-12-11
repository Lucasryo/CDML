using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro;

/// <summary>
/// v118 (A1): o dinheiro da correção de um horário lançado com o médico ou o paciente errado. A conta continua a do mesmo
/// agendamento (o pago fica; nada se cobra de novo nem se devolve sozinho). Paciente certo: conta, recebimentos e comprovante
/// passam para ele. Médico certo: a conta pela tabela acompanha o preço dele (valor combinado fica), e o repasse já fechado do
/// outro sai como ajuste no próximo. O que não dá para corrigir sem deixar documento no nome errado vira bloqueio, com o caminho.
/// </summary>
public sealed class ContaNaCorrecaoDoAtendimento(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : ServicoDoFinanceiro(dados, usuario, relogio), IContaNaCorrecaoDoAtendimento
{
    public const string Origem = "Correção do atendimento";

    public Task<EfeitoNaConta> PreverAsync(CorrecaoDoAtendimento c, CancellationToken ct = default) => FazerAsync(c, false, ct);

    public Task<EfeitoNaConta> AplicarAsync(CorrecaoDoAtendimento c, CancellationToken ct = default) => FazerAsync(c, true, ct);

    private async Task<EfeitoNaConta> FazerAsync(CorrecaoDoAtendimento c, bool gravar, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(c);
        var motivo = c.Motivo?.Trim() ?? string.Empty;
        if (gravar && motivo.Length < 3) throw new RegraVioladaException("Diga o motivo da correção: ele fica na trilha.", "motivo");
        var id = c.AgendamentoId;
        var a = await Dados.PrimeiroAsync(Dados.Ler<Agendamento>().Where(x => x.Id == id), ct).ConfigureAwait(false)
            ?? throw new NaoEncontradoException("Agendamento não encontrado: recarregue a tela.");
        var trocaMedico = c.ProfissionalDe != c.ProfissionalPara;
        var trocaPaciente = c.PacienteDe != c.PacientePara;
        if (!trocaMedico && !trocaPaciente) return new EfeitoNaConta(0m, null, null, 0m, 0m, null, null, null);

        var (chave, chaveDoExtra) = (ServicoDoBalcao.ChaveDoAtendimento(id), ServicoDoBalcao.ChaveDoExtra(id));
        var titulos = await Dados.ListarAsync((gravar ? Dados.Consultar<Titulo>() : Dados.Ler<Titulo>())
            .Where(t => (t.ChaveDeOrigem == chave || t.ChaveDeOrigem == chaveDoExtra) && t.CanceladoEm == null), ct).ConfigureAwait(false);
        var pago = titulos.Sum(t => t.Parcelas.Sum(p => p.ValorBaixado));
        EfeitoNaConta Bloqueado(string frase) => gravar ? throw new RegraVioladaException(frase, "correcao")
            : new EfeitoNaConta(pago, null, null, 0m, 0m, null, null, frase);

        if (a.ProfissionalId != c.ProfissionalDe || a.PacienteId != c.PacienteDe)
        {
            return Bloqueado("O atendimento mudou enquanto a tela estava aberta: recarregue e confira o médico e o paciente.");
        }

        if (await MesFechadoAsync(a.Data, ct).ConfigureAwait(false)) return Bloqueado(FraseDoMes(a.Data));
        if (a.ConvenioId is not null && a.GuiaId is not null) return Bloqueado(Agendamento.FraseDaGuiaCriada);

        var recebimentos = await Dados.ListarAsync((gravar ? Dados.Consultar<RecebimentoNoBalcao>() : Dados.Ler<RecebimentoNoBalcao>())
            .Where(r => r.AgendamentoId == id), ct).ConfigureAwait(false);
        if (await HouveDevolucaoAsync(id, recebimentos.Select(r => r.Id).ToList(), ct).ConfigureAwait(false))
        {
            return Bloqueado("Já houve devolução de dinheiro neste atendimento: o repasse e o comprovante levam essa conta. "
                + "Peça ao financeiro: desfazer a devolução, corrigir o atendimento e devolver de novo.");
        }

        var tituloIds = titulos.Select(t => (Guid?)t.Id).ToList();
        var movimentos = await Dados.ListarAsync((gravar ? Dados.Consultar<Movimento>() : Dados.Ler<Movimento>())
            .Where(m => tituloIds.Contains(m.TituloId)), ct).ConfigureAwait(false);
        var vivos = movimentos.Where(m => m.EstornadoPorId == null).Select(m => m.Id).ToList();
        var recibos = await Dados.ListarAsync(Dados.Ler<Recibo>().Where(r => vivos.Contains(r.MovimentoId) && r.CanceladoEm == null), ct).ConfigureAwait(false);
        var notas = await Dados.ListarAsync(Dados.Ler<NotaFiscalDeServico>().Where(n => vivos.Contains(n.MovimentoId) && n.Situacao != SituacaoDaNfse.Cancelada), ct)
            .ConfigureAwait(false);
        var nomeDoPaciente = await NomeAsync(c.PacienteDe, ct).ConfigureAwait(false);

        Contraparte? novoPaciente = null;
        if (trocaPaciente)
        {
            var para = c.PacientePara;
            novoPaciente = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(x => x.Id == para), ct).ConfigureAwait(false);
            if (novoPaciente is not { Ativa: true } || await Dados.ExisteAsync(Dados.Ler<Paciente>().Where(x => x.Id == para && x.MescladoNoId != null), ct).ConfigureAwait(false))
            {
                return Bloqueado("O cadastro escolhido está desativado ou foi unificado com outro: escolha o cadastro em uso do paciente.");
            }

            if (await Dados.ExisteAsync(Dados.Ler<ConsumoDePacote>().Where(x => x.AgendamentoId == id && x.DevolvidoEm == null), ct).ConfigureAwait(false))
            {
                return Bloqueado($"Este atendimento descontou uma sessão do pacote de {nomeDoPaciente}: use “Não usar o pacote” na linha do paciente e depois corrija.");
            }

            if (recibos.Count > 0)
            {
                return Bloqueado($"Já saiu o recibo nº {recibos[0].Identificacao} no nome de {nomeDoPaciente}, e cada recebimento tem um recibo só: "
                    + "peça ao financeiro para estornar o recebimento, corrija o atendimento e receba de novo no paciente certo.");
            }

            if (notas.Count > 0)
            {
                return Bloqueado($"Há nota fiscal deste atendimento no nome de {nomeDoPaciente}: cancele a nota em Financeiro, Notas fiscais, e depois corrija.");
            }

            foreach (var dia in movimentos.Select(m => m.Data).Distinct())
            {
                if (await MesFechadoAsync(dia, ct).ConfigureAwait(false)) return Bloqueado(FraseDoMes(dia));
            }
        }

        // A conta da consulta com o médico certo.
        var principal = titulos.FirstOrDefault(t => t.ChaveDeOrigem == chave);
        var (nomeDe, nomePara) = trocaMedico
            ? (await ContaDoAgendamento.NomeDoProfissionalAsync(Dados, c.ProfissionalDe, ct).ConfigureAwait(false),
                await ContaDoAgendamento.NomeDoProfissionalAsync(Dados, c.ProfissionalPara, ct).ConfigureAwait(false))
            : (string.Empty, string.Empty);
        decimal? valorDe = principal?.ValorTotal, valorPara = principal?.ValorTotal;
        if (principal is not null && trocaMedico && a.ConvenioId is null)
        {
            var precos = await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>().Where(p => p.Tipo == a.Tipo), ct).ConfigureAwait(false);
            var tabelaDe = await TabelaAsync(a, precos, c.ProfissionalDe, ct).ConfigureAwait(false);
            var tabelaPara = await TabelaAsync(a, precos, c.ProfissionalPara, ct).ConfigureAwait(false);
            // Só a conta que está no preço da tabela acompanha: o valor combinado (desconto, cortesia, acerto) não se refaz sozinho.
            if (tabelaPara is { } nova && nova != tabelaDe && principal.ValorTotal == tabelaDe) valorPara = nova;
            var atendido = a.Situacao == SituacaoDoAgendamento.Atendido || a.AtendidoEm is not null;
            if (valorPara < valorDe && (atendido || pago > 0) && !Usuario.Pode(PermissoesDaRecepcao.AjustarValorDoAtendimento))
            {
                return Bloqueado($"O preço com {nomePara} é menor ({Moeda(valorPara!.Value)}), e baixar o valor depois de atendido ou pago é da gerência: peça ao gerente.");
            }
        }

        var pagoNaConta = principal?.Parcelas.Sum(p => p.ValorBaixado) ?? 0m;
        var aReceber = Math.Max(0m, (valorPara ?? 0m) - pagoNaConta);
        var aDevolver = Math.Max(0m, pagoNaConta - (valorPara ?? 0m));
        var avisoDoRepasse = trocaMedico ? await RepasseDaCorrecao.AcertarAsync(Dados, a, c, nomeDe, nomePara, gravar, Hoje, Autor, Agora, ct).ConfigureAwait(false) : null;
        var avisoDoRecibo = AvisoDoRecibo(recebimentos.Where(r => !r.Estornado).ToList(), recibos, notas, trocaPaciente ? novoPaciente!.Nome : null,
            trocaMedico ? (nomeDe, nomePara) : null, valorDe != valorPara);

        if (gravar)
        {
            if (principal is not null && valorPara is { } certo && certo != principal.ValorTotal)
            {
                var antes = principal.ValorTotal;
                var competencia = await MesFechadoAsync(principal.Competencia, ct).ConfigureAwait(false) ? Hoje : principal.Competencia;
                AcertoDoValorDaConta.LevarSemSalvar(Dados, principal, certo, competencia, Origem, id, motivo, Hoje, Autor, Agora);
                await ServicoDasDevolucoesPendentes.MarcarSemSalvarAsync(Dados, principal, id, certo, ct).ConfigureAwait(false);
                Auditar("titulo.valor", nameof(Titulo), principal.Id, $"Conta a receber do atendimento: de {Moeda(antes)} para {Moeda(principal.ValorTotal)}", motivo);
            }

            foreach (var t in titulos)
            {
                if (trocaPaciente) t.TransferirContraparte(c.PacientePara);
                if (trocaMedico) t.DefinirDescricao(ComOMedicoCerto(t.Descricao, nomeDe, nomePara), t.Documento);
                Auditar("titulo.correcao-do-atendimento", nameof(Titulo), t.Id,
                    "Conta do atendimento corrigida" + (trocaPaciente ? $": de {nomeDoPaciente} para {novoPaciente!.Nome}" : string.Empty)
                    + (trocaMedico ? $": de {nomeDe} para {nomePara}" : string.Empty), motivo);
            }

            if (trocaPaciente) movimentos.ForEach(m => m.TransferirContraparte(c.PacientePara));
            foreach (var r in recebimentos)
            {
                r.CorrigirAtendimento(c.PacientePara, trocaMedico ? ComOMedicoCerto(r.Referente, nomeDe, nomePara) : r.Referente);
            }
        }

        return new EfeitoNaConta(pago, valorDe, valorPara, aReceber, aDevolver, avisoDoRepasse, avisoDoRecibo, null);
    }

    private static string ComOMedicoCerto(string texto, string de, string para) => texto.Replace($"com {de}", $"com {para}", StringComparison.Ordinal);

    private static string? AvisoDoRecibo(List<RecebimentoNoBalcao> comprovantes, List<Recibo> recibos, List<NotaFiscalDeServico> notas, string? pacienteNovo,
        (string De, string Para)? medico, bool mudouOValor)
    {
        var frases = new List<string>();
        if (comprovantes.Count > 0)
        {
            var numeros = string.Join(", ", comprovantes.Select(r => r.NumeroFormatado));
            var passa = pacienteNovo is not null ? $"o nome de {pacienteNovo}" : medico!.Value.Para;
            frases.Add($"Comprovante {numeros}: passa a mostrar {passa}. Se o papel já foi entregue, imprima outro.");
        }

        if (medico is { } m && recibos.Count > 0) frases.Add($"O recibo nº {recibos[0].Identificacao} cita {m.De} e fica como foi emitido.");
        if (medico is not null && notas.Count > 0)
        {
            frases.Add(mudouOValor ? "A nota fiscal deste atendimento saiu com o valor anterior: confira em Financeiro, Notas fiscais."
                : "A nota fiscal deste atendimento fica como foi emitida: confira em Financeiro, Notas fiscais.");
        }

        return frases.Count == 0 ? null : string.Join(" ", frases);
    }

    private async Task<bool> HouveDevolucaoAsync(Guid agendamentoId, List<Guid> recebimentos, CancellationToken ct)
    {
        if (await Dados.ExisteAsync(Dados.Ler<DevolucaoNoBalcao>().Where(x => recebimentos.Contains(x.RecebimentoId)), ct).ConfigureAwait(false)) return true;
        var marcas = await Dados.ListarAsync(Dados.Ler<RegistroDeAuditoria>().Where(x => x.Acao == RepasseDaTroca.AcaoDaDevolucaoLigada && x.EntidadeId == agendamentoId)
            .Select(x => x.Motivo), ct).ConfigureAwait(false);
        var saidas = marcas.Select(m => Guid.TryParseExact(m?.Split('|')[0], "N", out var s) ? s : Guid.Empty).Where(s => s != Guid.Empty).ToList();
        return saidas.Count > 0 && await Dados.ExisteAsync(Dados.Ler<Movimento>().Where(x => saidas.Contains(x.Id) && x.EstornadoPorId == null), ct).ConfigureAwait(false);
    }

    private async Task<decimal?> TabelaAsync(Agendamento a, List<PrecoDoParticular> precos, Guid profissionalId, CancellationToken ct)
    {
        var preco = await ContaDoAgendamento.PrecoPeloCatalogoAsync(Dados, precos, a.Tipo, a.CodigoDoProcedimento, profissionalId, a.Data, a.TipoDeAtendimentoId,
            a.TabelaDoConvenioId, ct).ConfigureAwait(false);
        return await ContaDoAgendamento.ValorDaTabelaAsync(Dados, a, preco, ct).ConfigureAwait(false);
    }

    private async Task<string> NomeAsync(Guid pacienteId, CancellationToken ct) =>
        await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(x => x.Id == pacienteId).Select(x => x.Nome), ct).ConfigureAwait(false) ?? "outro paciente";

    private Task<bool> MesFechadoAsync(DateOnly data, CancellationToken ct) =>
        Dados.ExisteAsync(Dados.Ler<FechamentoDeMes>().Where(f => f.Ano == data.Year && f.Mes == data.Month && f.ReabertoEm == null), ct);

    private static string FraseDoMes(DateOnly data) =>
        $"O mês de {data:MM/yyyy} já está fechado no Financeiro: para corrigir este atendimento, peça ao financeiro para reabrir o mês em Fechamento do mês.";
}
