using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Acesso;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao.Recibos;

/// <summary>
/// Emitir o recibo anual do particular para o Imposto de Renda. É dinheiro de um ano inteiro de um paciente: fica fora da recepção
/// de partida (que só vê a cobrança dela e os recebimentos dela de hoje) e nasce com Gerente e Financeiro.
/// </summary>
public static class PermissoesDosRecibos
{
    [Permissao("Pacientes", "emitir o recibo anual para o IR", PerfisDePartida = PerfilDePartida.Gerente | PerfilDePartida.Financeiro,
        Descricao = "Emitir e imprimir o recibo anual do particular de um paciente (total pago no ano, por profissional), para o Imposto de Renda.")]
    public const string EmitirReciboAnual = "Recepcao.EmitirReciboAnual";
}

/// <summary>Um pagamento como sai no recibo.</summary>
public sealed record PagamentoNoRecibo(DateOnly Data, string Profissional, string Referente, decimal Valor, string Comprovante);

/// <summary>
/// Um profissional do recibo (o prestador): nome, registro no conselho (CRM 100201/SP), CPF completo e quanto o paciente pagou a
/// ele no ano. Sem CPF cadastrado, <see cref="Cpf"/> é nulo e o recibo mostra a linha em branco e marcada; nunca um palpite.
/// </summary>
public sealed record ProfissionalNoRecibo(string Nome, string? Registro, string? Cpf, decimal Total);

/// <summary>Uma pessoa do recibo (pagador ou beneficiário), com o CPF completo (no recibo impresso não se mascara: Perguntão IRPF 2026, 368).</summary>
public sealed record PessoaNoRecibo(string Nome, string? Cpf);

/// <summary>O recibo anual do particular (recepção v8): o que o paciente pagou no ano, para o Imposto de Renda.</summary>
public sealed record ReciboAnualDoParticular(
    Guid PacienteId,
    string Paciente,
    PessoaNoRecibo Pagador,
    PessoaNoRecibo? Beneficiario,
    int Ano,
    decimal Total,
    IReadOnlyList<PagamentoNoRecibo> Pagamentos,
    IReadOnlyList<ProfissionalNoRecibo> Profissionais,
    string Clinica,
    string? Endereco,
    string? Telefone,
    string? Cnpj,
    string EmitidoPor,
    DateTimeOffset EmitidoEm)
{
    public bool Vazio => Pagamentos.Count == 0;

    /// <summary>Pagador e beneficiário são a mesma pessoa: uma linha só basta.</summary>
    public bool MesmaPessoa => Beneficiario is null;
}

public interface IServicoDoReciboAnual
{
    /// <summary>Os anos com pagamento do particular deste paciente (o mais recente primeiro), para o seletor da tela.</summary>
    Task<IReadOnlyList<int>> AnosComPagamentoAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>Monta o recibo do ano. Cada emissão fica na trilha (quem, quando, de quem e qual ano), sem os valores.</summary>
    Task<Resultado<ReciboAnualDoParticular>> EmitirAsync(Guid pacienteId, int ano, CancellationToken ct = default);
}

public sealed class ServicoDoReciboAnual(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario,
    ILeituraDosPagamentosDoParticular pagamentos) : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDoReciboAnual
{
    public async Task<IReadOnlyList<int>> AnosComPagamentoAsync(Guid pacienteId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDosRecibos.EmitirReciboAnual);
        var datas = await Dados.ListarAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => r.PacienteId == pacienteId && r.EstornadoEm == null).Select(r => r.Data), ct)
            .ConfigureAwait(false);
        return datas.Select(d => d.Year).Append(Hoje.Year).Distinct().OrderByDescending(a => a).ToList();
    }

    public Task<Resultado<ReciboAnualDoParticular>> EmitirAsync(Guid pacienteId, int ano, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDosRecibos.EmitirReciboAnual, async () =>
        {
            if (ano < 2000 || ano > Hoje.Year)
            {
                throw new RegraVioladaException($"Escolha um ano entre 2000 e {Hoje.Year}.", "ano");
            }

            var c = await ObterAsync(Dados.Ler<Contraparte>().Where(x => x.Id == pacienteId), "Paciente não encontrado.", null, ct).ConfigureAwait(false);
            var f = await Dados.PrimeiroAsync(Dados.Ler<Paciente>().Where(x => x.Id == pacienteId), ct).ConfigureAwait(false);
            var lidos = await pagamentos.DoPacienteNoAnoAsync(pacienteId, ano, ct).ConfigureAwait(false);
            var ids = lidos.Select(p => p.ProfissionalId).Distinct().ToList();
            var profs = (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => ids.Contains(p.Id)), ct).ConfigureAwait(false)).ToDictionary(p => p.Id);
            var contrapartes = profs.Values.Select(p => p.ContraparteId).OfType<Guid>().ToList();
            var cpfs = (await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(x => contrapartes.Contains(x.Id)), ct).ConfigureAwait(false)).ToDictionary(x => x.Id, Cpf);
            string? CpfDo(Guid id) => profs.TryGetValue(id, out var p) && p.ContraparteId is { } cid ? cpfs.GetValueOrDefault(cid) : null;
            // O pagador: o responsável cadastrado na ficha (menor, dependente), quando há; senão, o próprio paciente.
            var paciente = new PessoaNoRecibo(Paciente.NomeParaChamar(c.Nome, f?.NomeSocial), Cpf(c));
            var pagaOutro = f is { ResponsavelNome: { Length: > 0 } };
            var pagador = pagaOutro ? new PessoaNoRecibo(f!.ResponsavelNome!, Formatar(f.ResponsavelCpf)) : paciente;
            string Nome(Guid id) => profs.TryGetValue(id, out var p) ? p.Nome : "Profissional";
            var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
            var agora = Agora;

            var recibo = new ReciboAnualDoParticular(pacienteId, paciente.Nome, pagador, pagaOutro ? paciente : null, ano, lidos.Sum(p => p.Valor),
                lidos.Select(p => new PagamentoNoRecibo(p.Data, Nome(p.ProfissionalId), p.Referente, p.Valor, p.Comprovante)).ToList(),
                lidos.GroupBy(p => p.ProfissionalId)
                    .Select(g => new ProfissionalNoRecibo(Nome(g.Key), profs.TryGetValue(g.Key, out var p) ? Registro(p) : null, CpfDo(g.Key), g.Sum(x => x.Valor)))
                    .OrderByDescending(p => p.Total).ThenBy(p => p.Nome, StringComparer.Create(PtBr, true)).ToList(),
                config.NomeDaClinica ?? config.RazaoSocial ?? "Clínica", config.EnderecoNoRecibo, config.TelefoneDaClinica,
                Formatar(config.DocumentoDoRecebedor), Autor.Nome, agora);
            Auditar("recepcao.recibo-anual", nameof(Paciente), pacienteId, $"Recibo anual do particular de {ano} emitido para {c.Nome}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return recibo;
        }, ct);

    /// <summary>O registro como sai no recibo: "CRM 12345/RJ"; nulo quando o cadastro não tem.</summary>
    public static string? Registro(ProfissionalDaClinica p)
    {
        ArgumentNullException.ThrowIfNull(p);
        return string.IsNullOrWhiteSpace(p.Conselho) || string.IsNullOrWhiteSpace(p.NumeroNoConselho)
            ? null
            : $"{p.Conselho} {p.NumeroNoConselho}{(string.IsNullOrWhiteSpace(p.UfDoConselho) ? string.Empty : "/" + p.UfDoConselho)}";
    }

    /// <summary>O CPF completo e formatado (000.000.000-00), para o recibo impresso; nulo se o cadastro não tem CPF.</summary>
    public static string? Cpf(Contraparte c) => c is { TipoDeDocumento: TipoDeDocumento.Cpf } ? Formatar(c.Documento) : null;

    private static string? Formatar(string? documento)
    {
        if (string.IsNullOrWhiteSpace(documento))
        {
            return null;
        }

        try
        {
            return DocumentoFiscal.Ler(documento).Formatado;
        }
        catch (RegraVioladaException)
        {
            return documento;
        }
    }
}
