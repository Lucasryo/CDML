using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>Os documentos para entregar: protocolar, pedir ao profissional, chegou, avisar, entregar e cancelar.</summary>
public sealed partial class ServicoDasPendencias
{
    /// <summary>Quantos dias o documento entregue ou cancelado continua na lista (depois, só na ficha e na trilha).</summary>
    public const int DiasDosEntregues = 7;

    public async Task<IReadOnlyList<DocumentoNaTela>> DocumentosAsync(bool soOsMeus, CancellationToken ct = default)
    {
        var desde = Agora.AddDays(-DiasDosEntregues);
        var q = Dados.Ler<DocumentoParaEntregar>().Where(d => (d.Situacao != SituacaoDoDocumento.Entregue && d.Situacao != SituacaoDoDocumento.Cancelado)
            || d.EntregueEm >= desde || d.CanceladoEm >= desde);
        if (soOsMeus)
        {
            ExigirLeitura(PermissoesDaRecepcao.VerPropriaAgenda);
            if (await MeuProfissionalAsync(ct).ConfigureAwait(false) is not { } meu) return [];
            q = q.Where(d => d.ProfissionalId == meu);
        }
        else
        {
            ExigirLeitura(PermissoesDasPendencias.Documentos);
        }

        return await DocumentosNaTelaAsync(await Dados.ListarAsync(q, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
    }

    private async Task<List<DocumentoNaTela>> DocumentosNaTelaAsync(List<DocumentoParaEntregar> documentos, CancellationToken ct)
    {
        if (documentos.Count == 0) return [];
        var pessoas = await PessoasAsync(documentos.Select(d => d.PacienteId), ct).ConfigureAwait(false);
        var profissionais = await ProfissionaisPorIdAsync(ct).ConfigureAwait(false);
        var hoje = Hoje;
        return documentos
            .Select(d => NaTela(d, pessoas.GetValueOrDefault(d.PacienteId), d.ProfissionalId is { } p ? profissionais.GetValueOrDefault(p).Nome : null, hoje))
            .OrderBy(d => d.Situacao is SituacaoDoDocumento.Entregue or SituacaoDoDocumento.Cancelado)
            .ThenBy(d => d.Parado is null)
            .ThenBy(d => d.PrometidoPara ?? DateOnly.MaxValue)
            .ThenBy(d => d.PedidoEm)
            .ToList();
    }

    private static DocumentoNaTela NaTela(DocumentoParaEntregar d, (string Nome, string? Telefone) pessoa, string? profissional, DateOnly hoje) =>
        new(d.Id, d.Protocolo, d.PacienteId, pessoa.Nome ?? "Paciente", pessoa.Telefone, d.Tipo, d.Descricao, d.ProfissionalId, profissional, d.Situacao, d.PrometidoPara,
            d.Observacao, d.PedidoEm, d.PedidoPorNome, d.NaClinicaEm, d.AvisadoEm, d.AvisadoPorNome, d.MeioDoAviso, d.EntregueEm, d.EntreguePorNome, d.Forma, d.QuemRetirou,
            d.RetiradoPorNome, d.DocumentoDeQuemRetirou, d.EnviadoPara, RegrasDosDocumentos.Parado(d, hoje), d.MotivoDoCancelamento);

    public Task<Resultado<DocumentoNaTela>> ProtocolarDocumentoAsync(DadosDoDocumento dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasPendencias.Documentos, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var paciente = await ObterAsync(Dados.Ler<Contraparte>().Where(c => c.Id == dados.PacienteId && c.Tipo == TipoDeContraparte.Paciente),
                "Escolha o paciente.", "paciente", ct).ConfigureAwait(false);
            string? profissional = null;
            if (dados.ProfissionalId is { } p)
            {
                profissional = (await ObterAsync(Dados.Ler<ProfissionalDaClinica>().Where(x => x.Id == p && x.Ativo), "Escolha um profissional ativo.", "profissional", ct)
                    .ConfigureAwait(false)).Nome;
            }

            var d = DocumentoParaEntregar.Protocolar(dados, Autor, Agora);
            Dados.Adicionar(d);
            Auditar("recepcao.documento", nameof(DocumentoParaEntregar), d.Id,
                $"{RegrasDosDocumentos.Rotulo(d.Tipo)} protocolado ({d.Protocolo}): {RegrasDosDocumentos.Rotulo(d.Situacao).ToLowerInvariant()}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            var pessoas = await PessoasAsync([paciente.Id], ct).ConfigureAwait(false);
            return NaTela(d, pessoas.GetValueOrDefault(paciente.Id), profissional, Hoje);
        }, ct);

    public Task<Resultado> DocumentoNaClinicaAsync(Guid documentoId, CancellationToken ct = default) =>
        ExecutarAsync(Usuario.Pode(PermissoesDasPendencias.Documentos) ? PermissoesDasPendencias.Documentos : PermissoesDaRecepcao.VerPropriaAgenda, async () =>
        {
            var d = await ObterAsync(Dados.Consultar<DocumentoParaEntregar>().Where(x => x.Id == documentoId), "Documento não encontrado: recarregue a tela.", null, ct)
                .ConfigureAwait(false);

            // O profissional só marca pronto o documento pedido a ele.
            if (!Usuario.Pode(PermissoesDasPendencias.Documentos) && (d.ProfissionalId is null || d.ProfissionalId != await MeuProfissionalAsync(ct).ConfigureAwait(false)))
            {
                throw new SemPermissaoException("Este documento não foi pedido a você.");
            }

            var pedidoAoProfissional = d.Situacao == SituacaoDoDocumento.PedidoAoProfissional;
            d.ChegouNaClinica(Autor, Agora);
            Auditar("recepcao.documento-na-clinica", nameof(DocumentoParaEntregar), d.Id,
                pedidoAoProfissional ? $"{d.Protocolo}: pronto, entregue à recepção" : $"{d.Protocolo}: chegou à clínica");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> AvisarDocumentoAsync(Guid documentoId, MeioDeContato meio, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasPendencias.Documentos, async () =>
        {
            var d = await ObterAsync(Dados.Consultar<DocumentoParaEntregar>().Where(x => x.Id == documentoId), "Documento não encontrado: recarregue a tela.", null, ct)
                .ConfigureAwait(false);
            d.RegistrarAviso(meio, Autor, Agora);

            // O aviso vai para a ficha, sem dizer o que é o documento além do tipo.
            Dados.Adicionar(ContatoComPaciente.Registrar(d.PacienteId, meio, $"Avisado: {RegrasDosDocumentos.Rotulo(d.Tipo).ToLowerInvariant()} pronto para retirar (protocolo {d.Protocolo})",
                Autor, Agora));
            Auditar("recepcao.documento-aviso", nameof(DocumentoParaEntregar), d.Id, $"{d.Protocolo}: paciente avisado ({ContatoComPaciente.Rotulo(meio)})");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> EntregarDocumentoAsync(Guid documentoId, DadosDaEntrega dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasPendencias.Documentos, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var d = await ObterAsync(Dados.Consultar<DocumentoParaEntregar>().Where(x => x.Id == documentoId), "Documento não encontrado: recarregue a tela.", null, ct)
                .ConfigureAwait(false);
            d.Entregar(dados, Autor, Agora);
            Auditar("recepcao.documento-entregue", nameof(DocumentoParaEntregar), d.Id, d.Forma == FormaDeEntrega.Retirado
                ? $"{d.Protocolo}: retirado por {(d.QuemRetirou is { } q ? RegrasDosDocumentos.Rotulo(q).ToLowerInvariant() : "—")}{(d.RetiradoPorNome is { } n ? $" ({n})" : string.Empty)}, {d.DocumentoDeQuemRetirou}"
                : $"{d.Protocolo}: {RegrasDosDocumentos.Rotulo(d.Forma!.Value).ToLowerInvariant()}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> CancelarDocumentoAsync(Guid documentoId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasPendencias.Documentos, async () =>
        {
            var d = await ObterAsync(Dados.Consultar<DocumentoParaEntregar>().Where(x => x.Id == documentoId), "Documento não encontrado: recarregue a tela.", null, ct)
                .ConfigureAwait(false);
            d.Cancelar(motivo, Autor, Agora);
            Auditar("recepcao.documento-cancelado", nameof(DocumentoParaEntregar), d.Id, $"{d.Protocolo}: cancelado", d.MotivoDoCancelamento);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);
}
