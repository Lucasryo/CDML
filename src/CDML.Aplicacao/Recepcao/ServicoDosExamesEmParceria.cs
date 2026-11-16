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
/// O exame em parceria, feito via convênio (decisão do dono, 16/11/2026: "exames em parceria são exames realizados via convênio e
/// geram guia. Os parceiros são os convênios que serão cadastrados"). O pedido da recepção nasce junto com o rascunho da guia
/// SP/SADT para o convênio parceiro, pelo MESMO caso de uso do faturamento que o atendimento usa
/// (<see cref="ServicoDeGuias.AdicionarRascunhoAsync"/>), num salvamento só; a regra do pedido mora em <see cref="RegrasDaParceria"/>.
/// A autorização prévia é a do faturamento: a guia sem senha de um convênio que exige entra na fila de Autorizações. Não ocupa a
/// grade de ninguém da clínica.
/// </summary>
public sealed class ServicoDosExamesEmParceria(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDosExamesEmParceria
{
    /// <summary>Quantos dias para trás a lista mostra (o que já virou guia segue no faturamento).</summary>
    public const int DiasDaLista = 90;

    /// <summary>Quantas vezes o salvamento tenta de novo quando outra guia pegou o mesmo número no mesmo instante.</summary>
    private const int Tentativas = 5;

    public async Task<IReadOnlyList<PedidoEmParceriaNaTela>> ListarAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var desde = Agora.AddDays(-DiasDaLista);
        var pedidos = await Dados.ListarAsync(Dados.Ler<PedidoDeExameEmParceria>().Where(p => p.CriadoEm >= desde), ct).ConfigureAwait(false);
        if (pedidos.Count == 0)
        {
            return [];
        }

        var guiasIds = pedidos.Select(p => p.GuiaId).ToList();
        var guias = (await Dados.ListarAsync(Dados.Ler<Guia>().Where(g => guiasIds.Contains(g.Id)), ct).ConfigureAwait(false)).ToDictionary(g => g.Id);
        var pacientesIds = pedidos.Select(p => p.PacienteId).Distinct().ToList();
        var pacientes = (await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(c => pacientesIds.Contains(c.Id)).Select(c => new { c.Id, c.Nome }), ct).ConfigureAwait(false))
            .ToDictionary(c => c.Id, c => c.Nome);
        var conveniosIds = pedidos.Select(p => p.ConvenioId).Distinct().ToList();
        var convenios = (await Dados.ListarAsync(
            from cv in Dados.Ler<ConvenioDeFaturamento>().Where(c => conveniosIds.Contains(c.Id))
            join p in Dados.Ler<Contraparte>() on cv.ContraparteId equals p.Id
            select new { Convenio = cv, p.Nome }, ct).ConfigureAwait(false)).ToDictionary(c => c.Convenio.Id);
        var documentosIds = pedidos.Where(p => p.DocumentoId is not null).Select(p => p.DocumentoId!.Value).ToList();
        var protocolos = documentosIds.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<DocumentoParaEntregar>().Where(d => documentosIds.Contains(d.Id))
            .Select(d => new { d.Id, d.Protocolo }), ct).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Protocolo);

        return pedidos.Where(p => guias.ContainsKey(p.GuiaId)).OrderByDescending(p => p.CriadoEm).Select(p =>
        {
            var g = guias[p.GuiaId];
            var cv = convenios.GetValueOrDefault(p.ConvenioId);
            return new PedidoEmParceriaNaTela(p.Id, p.PacienteId, pacientes.GetValueOrDefault(p.PacienteId) ?? "Paciente", p.Exame, cv?.Nome ?? "Convênio", p.DataDoExame,
                g.Id, g.Numero, g.Situacao, cv is not null && AguardaAutorizacao(g, cv.Convenio),
                p.DocumentoId is { } d ? protocolos.GetValueOrDefault(d) : null, p.CriadoEm, p.CriadoPorNome);
        }).ToList();
    }

    public async Task<PrevisaoDoPedidoEmParceria> PreverAsync(Guid pacienteId, Guid exameId, Guid convenioId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var exame = await Dados.PrimeiroAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Id == exameId), ct).ConfigureAwait(false);
        var convenio = await Dados.PrimeiroAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Id == convenioId), ct).ConfigureAwait(false);
        var carteirinhas = (await CarteirinhasAsync([pacienteId], ct).ConfigureAwait(false)).Select(c => c.ParaAviso());
        var carteirinha = RegrasDaAgenda.CarteirinhaDoDia(convenioId, carteirinhas, Hoje);
        return new PrevisaoDoPedidoEmParceria(carteirinha?.Numero, carteirinha?.Validade, RegrasDaAutorizacaoPrevia.Exige(convenio, exame?.CodigoDoProcedimento));
    }

    public Task<Resultado<PedidoEmParceriaFeito>> PedirAsync(DadosDoPedidoEmParceria dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.PedirExameEmParceria, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            for (var tentativa = 1; ; tentativa++)
            {
                var feito = await PedirSemSalvarAsync(dados, ct).ConfigureAwait(false);
                try
                {
                    await Dados.SalvarAsync(ct).ConfigureAwait(false);
                    return feito;
                }
                catch (RegistroRepetidoException) when (tentativa < Tentativas)
                {
                    // Outra guia pegou o mesmo número no mesmo instante: refaz desde a leitura (nada foi gravado).
                    Dados.Descartar();
                }
            }
        }, ct);

    /// <summary>Confere tudo e acrescenta o pedido, a guia, a carteirinha, o protocolo e a trilha, sem salvar.</summary>
    private async Task<PedidoEmParceriaFeito> PedirSemSalvarAsync(DadosDoPedidoEmParceria d, CancellationToken ct)
    {
        if (d.PacienteId is not { } pacienteId || pacienteId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha o paciente.", "paciente");
        }

        if (d.ExameId is not { } exameId)
        {
            throw new RegraVioladaException("Escolha o exame.", "exame");
        }

        var exame = await Dados.PrimeiroAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Id == exameId), ct).ConfigureAwait(false);
        RegrasDaParceria.ConferirPedido(exame, d.ConvenioId, d.DataDoExame, Hoje);
        var convenioId = d.ConvenioId!.Value;
        var data = d.DataDoExame!.Value;
        RegrasDaParceria.ConferirSenha(d.Senha, d.ValidadeDaSenha, data);

        // O mesmo pedido duas vezes (duplo clique, ou outra pessoa no balcão) não gera duas guias: a guia que vale é a que já existe.
        var exameId2 = exame!.Id;
        var repetido = await Dados.PrimeiroAsync(
            from p in Dados.Ler<PedidoDeExameEmParceria>().Where(p => p.PacienteId == pacienteId && p.TipoDeAtendimentoId == exameId2 && p.ConvenioId == convenioId && p.DataDoExame == data)
            join g in Dados.Ler<Guia>().Where(g => g.Situacao != SituacaoDaGuia.Cancelada) on p.GuiaId equals g.Id
            select (long?)g.Numero, ct).ConfigureAwait(false);
        if (repetido is { } numeroJaPedido)
        {
            throw new RegraVioladaException($"{exame.Nome} já foi pedido para este paciente, neste convênio e neste dia (guia {numeroJaPedido}). Para pedir de novo, o faturamento cancela aquela guia.", "exame");
        }

        var paciente = await ObterAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId && c.Tipo == TipoDeContraparte.Paciente && c.Ativa),
            "Paciente não encontrado ou desativado: escolha outro.", "paciente", ct).ConfigureAwait(false);
        var convenio = await ObterAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Id == convenioId), "Convênio não encontrado: recarregue a tela.", "convenio", ct)
            .ConfigureAwait(false);
        var nomeDoConvenio = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == convenio.ContraparteId).Select(c => c.Nome), ct).ConfigureAwait(false) ?? "convênio";

        // A carteirinha: a do cadastro, conferida. Número diferente (ou novo) vira a carteirinha do paciente no mesmo salvamento.
        var numero = string.IsNullOrWhiteSpace(d.NumeroDaCarteirinha) ? null : d.NumeroDaCarteirinha.Trim();
        if (numero is null)
        {
            throw new RegraVioladaException("Informe o número da carteirinha do convênio (vai na guia).", "carteirinha");
        }

        if (numero.Length > 20)
        {
            throw new RegraVioladaException("O número da carteirinha tem até 20 caracteres (TISS).", "carteirinha");
        }

        // O resultado, quando a recepção acompanha: protocolado em "Documentos para entregar", aguardando chegar do parceiro.
        DocumentoParaEntregar? documento = null;
        if (d.AcompanharResultado)
        {
            Exigir(PermissoesDasPendencias.Documentos);
            documento = DocumentoParaEntregar.Protocolar(new DadosDoDocumento(pacienteId, TipoDoDocumentoParaEntregar.ResultadoDeExame, exame!.Nome,
                InicioDoDocumento.AguardarChegar, null, d.ResultadoPrometidoPara, $"Exame em parceria: {nomeDoConvenio}"), Autor, Agora);
            Dados.Adicionar(documento);
            Auditar("recepcao.documento", nameof(DocumentoParaEntregar), documento.Id,
                $"{RegrasDosDocumentos.Rotulo(documento.Tipo)} protocolado ({documento.Protocolo}): {RegrasDosDocumentos.Rotulo(documento.Situacao).ToLowerInvariant()}");
        }

        var conferida = await ConferirCarteirinhaAsync(pacienteId, convenioId, numero, d.ValidadeDaCarteirinha, "no pedido em parceria", ct).ConfigureAwait(false);

        // O rascunho da guia, pelo caso de uso do faturamento (preço vigente, numeração, trilha). O executante fica em branco: o
        // exame é feito pelo parceiro, e o faturamento completa (nunca um palpite).
        var senha = string.IsNullOrWhiteSpace(d.Senha) ? null : d.Senha.Trim();
        var dadosDaGuia = new DadosDaGuia(TipoDeGuia.SpSadt, convenioId, pacienteId, paciente.Nome, numero, d.ValidadeDaCarteirinha, data,
            new ProfissionalDaGuia(string.Empty, string.Empty, string.Empty, string.Empty, string.Empty), senha, senha is null ? null : d.ValidadeDaSenha,
            [(exame!.CodigoDoProcedimento!, null, 1)], null, null, TipoDeAtendimento.Exame, senha is null ? null : Hoje);
        var guia = await ServicoDeGuias.AdicionarRascunhoAsync(Dados, dadosDaGuia, Autor, Agora, $"pela recepção, do pedido de {exame.Nome} em parceria", ct)
            .ConfigureAwait(false);

        var pedido = PedidoDeExameEmParceria.Registrar(pacienteId, exame, convenioId, data, guia.Id, documento?.Id, Autor, Agora);
        Dados.Adicionar(pedido);
        var aguarda = AguardaAutorizacao(guia, convenio);
        Auditar("recepcao.exame-em-parceria", nameof(PedidoDeExameEmParceria), pedido.Id,
            $"Pedido de {exame.Nome} em parceria ({nomeDoConvenio}) para {paciente.Nome}, em {data:dd/MM/yyyy}: rascunho da guia {guia.Numero} enviado ao faturamento"
            + (aguarda ? "; aguarda a autorização do convênio" : string.Empty) + $" ({conferida})");
        return new PedidoEmParceriaFeito(pedido.Id, guia.Numero, aguarda, documento?.Protocolo);
    }

    /// <summary>A guia ainda aberta de um convênio que exige autorização para o exame, e sem senha: está na fila de Autorizações.</summary>
    private static bool AguardaAutorizacao(Guia guia, ConvenioDeFaturamento convenio) =>
        guia.Situacao is SituacaoDaGuia.Rascunho or SituacaoDaGuia.Pronta && guia.SenhaDaAutorizacao is null
        && guia.Itens.Any(i => convenio.ExigeAutorizacaoPara(i.CodigoTuss));
}
