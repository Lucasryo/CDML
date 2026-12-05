using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>Recibo com numeração sequencial e PIX copia e cola da clínica (chave, nome e cidade da configuração).</summary>
public sealed class ServicoDeRecibos(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IGeradorDePix geradorDePix)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDeRecibos
{
    public Task<Resultado<DadosDoRecibo>> EmitirAsync(Guid movimentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Receber, async () =>
        {
            for (var tentativa = 1; ; tentativa++)
            {
                var existente = await Dados.PrimeiroAsync(Dados.Ler<Recibo>().Where(r => r.MovimentoId == movimentoId), ct).ConfigureAwait(false);
                if (existente is not null)
                {
                    return await MontarAsync(existente, ct).ConfigureAwait(false);
                }

                var m = await ObterAsync(Dados.Ler<Movimento>().Where(x => x.Id == movimentoId), "Recebimento não encontrado.", null, ct).ConfigureAwait(false);
                var contraparte = m.ContraparteId is { } cid ? await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == cid), ct).ConfigureAwait(false) : null;
                var titulo = m.TituloId is { } tid ? await Dados.PrimeiroAsync(Dados.Ler<Titulo>().Where(t => t.Id == tid), ct).ConfigureAwait(false) : null;
                var forma = m.FormaDePagamentoId is { } fid ? await Dados.PrimeiroAsync(Dados.Ler<FormaDePagamento>().Where(f => f.Id == fid).Select(f => f.Nome), ct).ConfigureAwait(false) : null;
                var numero = (await Dados.PrimeiroAsync(Dados.Ler<Recibo>().OrderByDescending(r => r.Numero).Select(r => (long?)r.Numero), ct).ConfigureAwait(false) ?? 0) + 1;
                var referente = titulo is null ? m.Descricao : ReferenteDe(titulo, m.ParcelaId);
                var parcela = m.ParcelaId is { } pid ? titulo?.Parcelas.FirstOrDefault(p => p.Id == pid) : null;
                var recebidoAntes = parcela is null ? 0m : Math.Max(0m, parcela.ValorBaixado - m.ValorPrincipal);
                // Quem pagou e o beneficiário: com responsável na ficha (menor, dependente), o responsável paga e o paciente é o beneficiário.
                var paciente = contraparte is null ? null : await Dados.PrimeiroAsync(Dados.Ler<CDML.Dominio.Recepcao.Paciente>().Where(p => p.Id == contraparte.Id), ct).ConfigureAwait(false);
                var (pagador, docDoPagador) = paciente?.ResponsavelNome is { } resp
                    ? (resp, paciente.ResponsavelCpf is { } rc ? DocumentoFiscal.Ler(rc).Formatado : null)
                    : (contraparte?.Nome ?? "—", contraparte?.DocumentoFormatado);
                var ano = Hoje.Year;
                var noAno = (await Dados.PrimeiroAsync(Dados.Ler<Recibo>().Where(r => r.Ano == ano).OrderByDescending(r => r.NumeroNoAno).Select(r => (int?)r.NumeroNoAno), ct).ConfigureAwait(false) ?? 0) + 1;
                var recibo = Recibo.Emitir(numero, m, pagador, docDoPagador, referente, forma, Autor, Agora, parcela?.Valor, recebidoAntes)
                    .NumerarNoAno(ano, noAno, NovoCodigo(), paciente is null ? null : contraparte!.Nome, paciente is null ? null : contraparte!.DocumentoFormatado);
                Dados.Adicionar(recibo);
                Auditar("recibo.emitido", nameof(Recibo), recibo.Id, $"Recibo nº {recibo.Identificacao} de {Moeda(recibo.Valor)} para {recibo.PagadorNome}");
                try
                {
                    await Dados.SalvarAsync(ct).ConfigureAwait(false);
                    return await MontarAsync(recibo, ct).ConfigureAwait(false);
                }
                catch (RegistroRepetidoException) when (tentativa < 5)
                {
                    // Outro recibo pegou o mesmo número (ou o mesmo recebimento) no mesmo instante: tenta de novo.
                    Dados.Descartar();
                }
            }
        }, ct);

    /// <summary>10 letras e algarismos sem os que se confundem (0/O, 1/I/L), em dois grupos: "K7QX-M4RT2".</summary>
    internal static string NovoCodigo()
    {
        const string alfabeto = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";
        var bytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(10);
        var c = new string(bytes.Select(b => alfabeto[b % alfabeto.Length]).ToArray());
        return $"{c[..4]}-{c[4..]}";
    }

    public Task<Resultado> CancelarAsync(long numero, string motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.CancelarDocumentos, async () =>
        {
            var r = await ObterAsync(Dados.Consultar<Recibo>().Where(x => x.Numero == numero), "Recibo não encontrado.", null, ct).ConfigureAwait(false);
            r.Cancelar(motivo, Autor, Agora);
            Auditar("recibo.cancelado", nameof(Recibo), r.Id, $"Recibo nº {r.Identificacao} cancelado", r.MotivoDoCancelamento);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<DadosDoRecibo?> ConferirAsync(string codigo, CancellationToken ct = default)
    {
        ExigirVer();
        var limpo = (codigo ?? string.Empty).Trim().ToUpperInvariant().Replace(" ", "", StringComparison.Ordinal);
        if (limpo.Length == 10) limpo = $"{limpo[..4]}-{limpo[4..]}";
        var r = await Dados.PrimeiroAsync(Dados.Ler<Recibo>().Where(x => x.CodigoDeConferencia == limpo), ct).ConfigureAwait(false);
        return r is null ? null : await MontarAsync(r, ct).ConfigureAwait(false);
    }

    public async Task<DadosDoRecibo?> ObterAsync(long numero, CancellationToken ct = default)
    {
        ExigirVer();
        var r = await Dados.PrimeiroAsync(Dados.Ler<Recibo>().Where(x => x.Numero == numero), ct).ConfigureAwait(false);
        return r is null ? null : await MontarAsync(r, ct).ConfigureAwait(false);
    }

    public Task<Resultado<CobrancaPixDaParcela>> GerarPixAsync(Guid parcelaId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Receber, async () =>
        {
            var t = await ObterAsync(Dados.Ler<Titulo>().Where(x => x.Parcelas.Any(p => p.Id == parcelaId)), "Parcela não encontrada.", null, ct).ConfigureAwait(false);
            if (t.Natureza != NaturezaDoTitulo.Receber || t.Cancelado)
            {
                throw new RegraVioladaException("PIX de cobrança só para conta a receber em aberto.", "parcela");
            }

            var p = t.ObterParcela(parcelaId);
            if (p.Saldo <= 0)
            {
                throw new RegraVioladaException("Esta parcela já está quitada.", "parcela");
            }

            var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
            var identificador = IdentificadorDe(parcelaId);
            var pix = GerarPix(config, p.Saldo, identificador, t.Descricao)
                ?? throw new RegraVioladaException("A chave PIX da clínica não está configurada: preencha chave, nome e cidade em Configuração do financeiro.", "pix");
            return new CobrancaPixDaParcela(parcelaId, p.Saldo, identificador, pix);
        }, ct);

    /// <summary>Até 25 caracteres alfanuméricos: aparece no extrato e ajuda a conciliar.</summary>
    public static string IdentificadorDe(Guid parcelaId) => "CDML" + parcelaId.ToString("N")[..21].ToUpperInvariant();

    private static string ReferenteDe(Titulo titulo, Guid? parcelaId)
    {
        var parcela = parcelaId is { } id ? titulo.Parcelas.FirstOrDefault(p => p.Id == id) : null;
        return titulo.Parcelas.Count > 1 && parcela is not null ? $"{titulo.Descricao} · parcela {parcela.Numero} de {titulo.Parcelas.Count}" : titulo.Descricao;
    }

    private PixGerado? GerarPix(ConfiguracaoDoFinanceiro config, decimal valor, string identificador, string mensagem) =>
        !config.PixConfigurado
            ? null
            : geradorDePix.Gerar(new CobrancaPix(config.ChavePix!, Sem(config.NomeDoRecebedor!, 25), Sem(config.CidadeDoRecebedor!, 15), valor, identificador, mensagem.Length > 40 ? mensagem[..40] : mensagem));

    private static string Sem(string texto, int maximo)
    {
        var limpo = TextoDeExtrato.Normalizar(texto);
        return limpo.Length > maximo ? limpo[..maximo] : limpo;
    }

    private async Task<DadosDoRecibo> MontarAsync(Recibo r, CancellationToken ct)
    {
        var m = await Dados.PrimeiroAsync(Dados.Ler<Movimento>().Where(x => x.Id == r.MovimentoId), ct).ConfigureAwait(false);
        var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
        decimal saldo = 0;
        PixGerado? pix = null;
        if (m?.ParcelaId is { } parcelaId)
        {
            saldo = await Dados.PrimeiroAsync(Dados.Ler<Parcela>().Where(p => p.Id == parcelaId).Select(p => (decimal?)(p.Valor - p.ValorBaixado)), ct).ConfigureAwait(false) ?? 0m;
            if (saldo > 0)
            {
                pix = GerarPix(config, saldo, IdentificadorDe(parcelaId), r.Referente);
            }
        }

        return new DadosDoRecibo(r.Numero, r.DataDoPagamento, r.Valor, Extenso.Reais(r.Valor), r.PagadorNome, r.PagadorDocumento, r.Referente, r.FormaDePagamento,
            config.NomeDoRecebedor, config.DocumentoDoRecebedor, config.EnderecoNoRecibo, r.EmitidoEm, r.EmitidoPorNome, m?.EstornadoPorId is not null, saldo, pix,
            r.ValorDoTitulo, r.RecebidoAntes, r.Identificacao, r.CodigoDeConferencia, r.BeneficiarioNome, r.BeneficiarioDocumento, r.Cancelado,
            r.MotivoDoCancelamento, r.CanceladoPorNome);
    }
}
