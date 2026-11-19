using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using D = CDML.Dominio.Cadastros;
using T = CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>Cadastros sobre IServicoDeCadastrosFinanceiros e IServicoDeContrapartes; CNPJ pela porta IConsultaDeCnpj.</summary>
public sealed class CadastrosSobreOMotor(IServicoDeCadastrosFinanceiros cadastros, IServicoDeContrapartes contrapartes, IRelogio relogio, IServiceProvider servicos) : ICadastros
{
    public async Task<IReadOnlyList<ContaFinanceira>> ContasAsync(CancellationToken ct = default)
        => (await cadastros.ListarContasAsync(true, ct)).Select(c => new ContaFinanceira(c.Id, c.Nome, c.Tipo switch
        {
            D.TipoDeContaFinanceira.CaixaFisico => T.TipoDeContaFinanceira.Caixa,
            D.TipoDeContaFinanceira.CartaoDeCredito => T.TipoDeContaFinanceira.CartaoDeCredito,
            _ => T.TipoDeContaFinanceira.ContaCorrente
        }, c.Banco, c.Agencia, c.Numero, c.SaldoInicial, c.DataDoSaldoInicial, c.Ativa)).ToList();

    public async Task<ResultadoDaAcao> SalvarContaAsync(ContaFinanceira conta, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(conta);
        var dados = new DadosDaContaFinanceira(conta.Nome.Trim(), conta.Tipo switch
        {
            T.TipoDeContaFinanceira.Caixa => D.TipoDeContaFinanceira.CaixaFisico,
            T.TipoDeContaFinanceira.CartaoDeCredito => D.TipoDeContaFinanceira.CartaoDeCredito,
            _ => D.TipoDeContaFinanceira.Banco
        }, conta.Banco, conta.Agencia, conta.Numero, conta.SaldoInicial, conta.SaldoEm ?? relogio.Hoje, null);
        var r = conta.Id == Guid.Empty ? await cadastros.CriarContaAsync(dados, ct) : await cadastros.AlterarContaAsync(conta.Id, dados, ct);
        if (r.Sucesso && conta.Id != Guid.Empty) r = await cadastros.DefinirContaAtivaAsync(conta.Id, conta.Ativa, ct);
        return Traducao.Acao(r, "Conta financeira salva.", Campos);
    }

    public async Task<IReadOnlyList<Categoria>> CategoriasAsync(CancellationToken ct = default)
    {
        var nos = await cadastros.ListarPlanoDeContasAsync(true, ct);
        var nomes = nos.ToDictionary(n => n.Id, n => n.Nome);
        return nos.Where(n => n.AceitaLancamento).OrderBy(n => n.Codigo, StringComparer.Ordinal)
            .Select(n => new Categoria(n.Id, n.Nome, n.Natureza == D.NaturezaDaCategoria.Receita ? TipoDeCategoria.Receita : TipoDeCategoria.Despesa,
                n.PaiId is { } p && nomes.TryGetValue(p, out var g) ? g : string.Empty, n.Ativa)).ToList();
    }

    /// <summary>
    /// Categoria nova entra sob o grupo de mesmo nome. O código no plano é o do grupo + o próximo número
    /// (pedido ao motor: gerar o código ele mesmo, para a regra não morar aqui).
    /// </summary>
    public async Task<ResultadoDaAcao> SalvarCategoriaAsync(Categoria categoria, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(categoria);
        var nos = await cadastros.ListarPlanoDeContasAsync(true, ct);
        if (categoria.Id != Guid.Empty)
        {
            var atual = nos.FirstOrDefault(n => n.Id == categoria.Id);
            if (atual is null) return ResultadoDaAcao.Recusado("Categoria não encontrada.");
            var r = await cadastros.AlterarCategoriaAsync(categoria.Id, atual.Codigo, categoria.Nome.Trim(), ct);
            if (r.Sucesso) r = await cadastros.DefinirCategoriaAtivaAsync(categoria.Id, categoria.Ativa, ct);
            return Traducao.Acao(r, "Categoria salva.", Campos);
        }
        var natureza = categoria.Tipo == TipoDeCategoria.Receita ? D.NaturezaDaCategoria.Receita : D.NaturezaDaCategoria.Despesa;
        var pai = nos.FirstOrDefault(n => !n.AceitaLancamento && n.Natureza == natureza && string.Equals(n.Nome, categoria.Grupo.Trim(), StringComparison.OrdinalIgnoreCase));
        if (pai is null) return ResultadoDaAcao.Recusado("Nada foi salvo.", new Dictionary<string, string> { ["Grupo"] = $"Não há grupo \"{categoria.Grupo}\" de {(natureza == D.NaturezaDaCategoria.Receita ? "receita" : "despesa")} no plano de contas." });
        // Código vazio: o motor dá o próximo do grupo (contar os filhos aqui colidia quando um deles tinha sido removido do meio).
        return Traducao.Criado(await cadastros.CriarCategoriaAsync(new DadosDaCategoria(string.Empty, categoria.Nome.Trim(), natureza, pai.Id, true), ct), "Categoria salva.", Campos);
    }

    public async Task<IReadOnlyList<CentroDeCusto>> CentrosAsync(CancellationToken ct = default)
        => (await cadastros.ListarCentrosDeCustoAsync(true, ct)).Select(c => new CentroDeCusto(c.Id, c.Nome, c.Ativo)).ToList();

    public async Task<ResultadoDaAcao> SalvarCentroAsync(CentroDeCusto centro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(centro);
        var todos = await cadastros.ListarCentrosDeCustoAsync(true, ct);
        if (centro.Id == Guid.Empty)
            return Traducao.Criado(await cadastros.CriarCentroDeCustoAsync(new DadosDoCentroDeCusto(string.Empty, centro.Nome.Trim()), ct), "Centro de custo salvo.", Campos);
        var atual = todos.FirstOrDefault(c => c.Id == centro.Id);
        var r = await cadastros.AlterarCentroDeCustoAsync(centro.Id, new DadosDoCentroDeCusto(atual?.Codigo ?? string.Empty, centro.Nome.Trim()), ct);
        if (r.Sucesso) r = await cadastros.DefinirCentroDeCustoAtivoAsync(centro.Id, centro.Ativo, ct);
        return Traducao.Acao(r, "Centro de custo salvo.", Campos);
    }

    public async Task<IReadOnlyList<Contraparte>> ContrapartesAsync(string busca, CancellationToken ct = default)
        => (await contrapartes.ListarAsync(new FiltroDeContrapartes(busca.Length == 0 ? null : busca, null, true, 1, 500), ct)).Itens
            .Select(c => new Contraparte(c.Id, c.Nome, c.DocumentoFormatado, c.Tipo switch
            {
                D.TipoDeContraparte.Paciente or D.TipoDeContraparte.Convenio => PapelDaContraparte.Cliente,
                D.TipoDeContraparte.Fornecedor or D.TipoDeContraparte.Profissional => PapelDaContraparte.Fornecedor,
                _ => PapelDaContraparte.ClienteEFornecedor
            }, c.Email, c.Telefone, null, c.Ativa, c.Tipo == D.TipoDeContraparte.Paciente, TipoNaTela(c.Tipo))).ToList();

    /// <summary>O tipo do cadastro como a escolha o agrupa ("Pacientes", "Convênios"...): a tela só lê.</summary>
    private static TipoDeCadastro TipoNaTela(D.TipoDeContraparte tipo) => tipo switch
    {
        D.TipoDeContraparte.Paciente => TipoDeCadastro.Paciente,
        D.TipoDeContraparte.Convenio => TipoDeCadastro.Convenio,
        D.TipoDeContraparte.Fornecedor => TipoDeCadastro.Fornecedor,
        D.TipoDeContraparte.Profissional => TipoDeCadastro.Profissional,
        _ => TipoDeCadastro.Outro
    };

    public async Task<ResultadoDaAcao> SalvarContraparteAsync(Contraparte contraparte, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(contraparte);
        if (contraparte.Id == Guid.Empty)
        {
            // Na criação, o papel escolhido na tela decide o tipo.
            var tipo = contraparte.Papel switch
            {
                PapelDaContraparte.Cliente => D.TipoDeContraparte.Paciente,
                PapelDaContraparte.Fornecedor => D.TipoDeContraparte.Fornecedor,
                _ => D.TipoDeContraparte.Outro
            };
            var novo = new DadosDaContraparte(tipo, contraparte.Nome.Trim(), null, contraparte.Documento, contraparte.Email, contraparte.Telefone, contraparte.Cidade, null, null);
            return Traducao.Criado(await contrapartes.CriarAsync(novo, ct), "Cadastro salvo.", Campos);
        }

        // Na edição, quem não edita PRESERVA: o tipo (convênio continua convênio, profissional continua profissional),
        // o nome fantasia, a observação, o prazo de recebimento (o faturamento vence por ele) e o endereço, se a tela não
        // trouxe outro. A tela só conhece Cliente/Fornecedor; trocar o tipo de um cadastro existente não é função dela.
        var atual = await contrapartes.ObterAsync(contraparte.Id, ct);
        if (atual is null) return ResultadoDaAcao.Recusado("Este cadastro não existe mais. Recarregue a página.", new Dictionary<string, string>());
        var dados = new DadosDaContraparte(atual.Tipo, contraparte.Nome.Trim(), atual.NomeFantasia, contraparte.Documento, contraparte.Email, contraparte.Telefone,
            contraparte.Cidade ?? atual.Endereco, atual.Observacao, atual.PrazoDeRecebimentoEmDias);
        var r = await contrapartes.AlterarAsync(contraparte.Id, dados, ct);
        if (r.Sucesso) r = await contrapartes.DefinirAtivaAsync(contraparte.Id, contraparte.Ativa, ct);
        return Traducao.Acao(r, "Cadastro salvo.", Campos);
    }

    public async Task<RespostaDeCnpj> ConsultarCnpjAsync(string cnpj, CancellationToken ct = default)
        => servicos.GetService(typeof(IConsultaDeCnpj)) is IConsultaDeCnpj consulta
            ? await consulta.ConsultarAsync(cnpj, ct)
            : new RespostaDeCnpj(DesfechoExterno.NaoConfigurado, null, "A consulta de CNPJ não está instalada nesta versão.");

    private static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["nome"] = "Nome", ["Nome"] = "Nome", ["Documento"] = "Documento", ["documento"] = "Documento", ["Codigo"] = "Nome",
    };
}

/// <summary>
/// Integrações: PIX e dados da clínica por IServicoDeConfiguracaoDoFinanceiro; e-mail por IVerificacaoDoEmail (estado,
/// pendências, último teste e o e-mail de teste; a chave nunca chega aqui); feriados nacionais pelo calendário e os
/// locais por IServicoDeFeriadosLocais.
/// </summary>
public sealed class IntegracoesSobreOMotor(IServicoDeConfiguracaoDoFinanceiro configuracao, IServicoDeFeriadosLocais feriadosLocais, IVerificacaoDoEmail email,
    IRelogio relogio, IServiceProvider servicos) : IIntegracoesDaClinica
{
    public async Task<ConfiguracoesDeIntegracao> LerAsync(CancellationToken ct = default)
    {
        var c = await configuracao.ObterAsync(ct);
        return new(await EmailAsync(ct), new(c.ChavePix, c.NomeDoRecebedor, c.CidadeDoRecebedor), await FeriadosAsync(ct),
            new(c.RazaoSocial, c.NomeDaClinica, c.DocumentoDoRecebedor, c.EnderecoNoRecibo, c.TelefoneDaClinica, c.Cnes));
    }

    private async Task<EstadoDoEmail> EmailAsync(CancellationToken ct)
    {
        var e = await email.EstadoAsync(ct);
        var modo = e.Modo switch { ModoDoEnvioDeEmail.Arquivo => ModoDoEmail.Arquivo, ModoDoEnvioDeEmail.Resend => ModoDoEmail.Resend, _ => ModoDoEmail.Desligado };
        var ultimo = e.UltimoTeste is { } u ? new UltimoTesteDeEmailNaTela(u.Em, u.Por, u.Para, Desfecho(u.Desfecho), u.Frase) : null;
        var (rotulo, tom) = RotuloDoEmail(e.Situacao);
        return new(modo, e.Configurado, e.Remetente, e.Pendencias, ultimo, rotulo, tom, FraseDoRemetente(e.Situacao, e.Remetente));
    }

    /// <summary>Só no "ligado" os e-mails saem do remetente; nos outros casos a frase não promete envio.</summary>
    public static string? FraseDoRemetente(SituacaoDoEnvioDeEmail situacao, string? remetente) => remetente is null ? null : situacao switch
    {
        SituacaoDoEnvioDeEmail.Ligado => $"Recibos e lembretes saem de {remetente}.",
        SituacaoDoEnvioDeEmail.SoEmArquivo => $"Os e-mails são gravados em arquivo com o remetente {remetente}. Nada sai para o paciente.",
        _ => $"Remetente configurado: {remetente}. Nada sai enquanto o envio não estiver ligado.",
    };

    /// <summary>O selo do e-mail em cada situação (a prévia usa o mesmo). Arquivo nunca parece "ligado": nada sai.</summary>
    public static (string Rotulo, string Tom) RotuloDoEmail(SituacaoDoEnvioDeEmail situacao) => situacao switch
    {
        SituacaoDoEnvioDeEmail.Ligado => ("Ligado", "sucesso"),
        SituacaoDoEnvioDeEmail.SoEmArquivo => ("Só em arquivo (nada sai)", "atencao"),
        SituacaoDoEnvioDeEmail.FaltaConfigurar => ("Falta configurar", "atencao"),
        _ => ("Desligado", ""),
    };

    private static DesfechoDoTesteDeEmail Desfecho(DesfechoExterno d) => d switch
    {
        DesfechoExterno.Sucesso => DesfechoDoTesteDeEmail.Aceito,
        DesfechoExterno.Recusado => DesfechoDoTesteDeEmail.Recusado,
        DesfechoExterno.NaoConfigurado => DesfechoDoTesteDeEmail.NaoLigado,
        _ => DesfechoDoTesteDeEmail.NaoConfirmado,
    };

    public async Task<ResultadoDoTesteDeEmail> EnviarEmailDeTesteAsync(string? para, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(para))
            return new(false, null, "Nada foi enviado.", new Dictionary<string, string> { ["Para"] = "Digite o endereço que vai receber o teste." }, null);
        var r = await email.EnviarTesteAsync(para, ct);
        if (!r.Sucesso)
        {
            var erros = r.Campo == "para" ? new Dictionary<string, string> { ["Para"] = r.Mensagem! } : new Dictionary<string, string>();
            return new(false, null, r.Mensagem ?? "Nada foi enviado.", erros, null);
        }

        return new(true, Desfecho(r.Valor!.Desfecho), r.Valor.Frase, new Dictionary<string, string>(), await EmailAsync(ct));
    }

    private async Task<IReadOnlyList<FeriadoNaTela>> FeriadosAsync(CancellationToken ct)
    {
        var hoje = relogio.Hoje;
        var nacionais = servicos.GetService(typeof(ICalendarioDeDiasUteis)) is ICalendarioDeDiasUteis cal
            ? new[] { hoje.Year, hoje.Year + 1 }.SelectMany(cal.FeriadosDoAno).Where(f => f.Nacional).Select(f => new FeriadoNaTela(null, f.Data, f.Nome, TipoDeFeriado.Nacional))
            : [];
        var locais = (await feriadosLocais.ListarAsync(null, ct)).Select(f => new FeriadoNaTela(f.Id, f.Data, f.Nome,
            f.Abrangencia == Dominio.Financeiro.AbrangenciaDoFeriado.Estadual ? TipoDeFeriado.Estadual : TipoDeFeriado.Municipal));
        return nacionais.Concat(locais).Where(f => f.Data >= hoje && f.Data < hoje.AddYears(1)).OrderBy(f => f.Data).ToList();
    }

    /// <summary>Salvar a configuração reescreve todos os campos: o que esta tela não mexe vai como está.</summary>
    private static DadosDaConfiguracaoDoFinanceiro Com(ConfiguracaoDoFinanceiroVista c, ChavePixDaClinica? pix = null, DadosDaClinica? clinica = null) => new(
        c.LimiteDeAprovacao, pix is null ? c.ChavePix : pix.Chave, pix is null ? c.NomeDoRecebedor : pix.NomeDoRecebedor, pix is null ? c.CidadeDoRecebedor : pix.Cidade,
        clinica is null ? c.DocumentoDoRecebedor : clinica.Cnpj, clinica is null ? c.EnderecoNoRecibo : clinica.Endereco,
        c.ToleranciaDeDiasNaConciliacao, c.HorizonteDeRecorrenciaEmMeses, c.LimitesDasFaixasDeAtraso,
        clinica is null ? c.NomeDaClinica : clinica.NomeDeExibicao, clinica is null ? c.RazaoSocial : clinica.RazaoSocial, clinica is null ? c.TelefoneDaClinica : clinica.Telefone,
        // CNES em branco apaga (nulo manteria o atual): sem ele, o lote TISS fica bloqueado, e a tela diz isso.
        clinica is null ? null : clinica.Cnes ?? string.Empty);

    private static string? Limpo(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public async Task<ResultadoDaAcao> SalvarPixAsync(ChavePixDaClinica pix, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pix);
        var c = await configuracao.ObterAsync(ct);
        var r = await configuracao.SalvarAsync(Com(c, pix: new(Limpo(pix.Chave), Limpo(pix.NomeDoRecebedor), Limpo(pix.Cidade))), ct);
        return Traducao.Acao(r, "Chave PIX salva. Os próximos recibos já saem com ela.",
            new Dictionary<string, string> { ["ChavePix"] = "Chave", ["CidadeDoRecebedor"] = "Cidade" });
    }

    public async Task<ResultadoDaAcao> SalvarClinicaAsync(DadosDaClinica clinica, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(clinica);
        var c = await configuracao.ObterAsync(ct);
        var limpo = new DadosDaClinica(Limpo(clinica.RazaoSocial), Limpo(clinica.NomeDeExibicao), Limpo(clinica.Cnpj), Limpo(clinica.Endereco), Limpo(clinica.Telefone), Limpo(clinica.Cnes));
        var r = await configuracao.SalvarAsync(Com(c, clinica: limpo), ct);
        return Traducao.Acao(r, "Dados da clínica salvos. Menu, recibos e mensagens já usam os novos.",
            new Dictionary<string, string>
            {
                ["DocumentoDoRecebedor"] = "Cnpj", ["EnderecoNoRecibo"] = "Endereco", ["NomeDaClinica"] = "NomeDeExibicao", ["TelefoneDaClinica"] = "Telefone", ["cnes"] = "Cnes",
            });
    }

    public async Task<ResultadoDaAcao> AdicionarFeriadoAsync(DateOnly? data, string? nome, TipoDeFeriado? tipo, CancellationToken ct = default)
    {
        if (Traducao.Faltando((data is null, "Data", "Informe a data."), (string.IsNullOrWhiteSpace(nome), "Nome", "Informe o nome do feriado."),
                (tipo is null or TipoDeFeriado.Nacional, "Tipo", "Escolha estadual ou municipal; os nacionais já vêm da lista oficial.")) is { } falta)
            return falta;
        var abrangencia = tipo == TipoDeFeriado.Estadual ? Dominio.Financeiro.AbrangenciaDoFeriado.Estadual : Dominio.Financeiro.AbrangenciaDoFeriado.Municipal;
        var r = await feriadosLocais.IncluirAsync(new(data!.Value, nome!.Trim(), abrangencia), ct);
        return Traducao.Acao(r, "Feriado salvo. Vencimentos e envios nesse dia passam para o próximo dia útil.", new Dictionary<string, string> { ["data"] = "Data", ["nome"] = "Nome" });
    }

    public async Task<ResultadoDaAcao> RemoverFeriadoAsync(Guid id, CancellationToken ct = default)
        => Traducao.Acao(await feriadosLocais.RemoverAsync(id, ct), "Feriado removido.");
}
