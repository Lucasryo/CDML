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

    public async Task<ResultadoDaAcao> CarregarPlanoInicialAsync(CancellationToken ct = default)
    {
        var r = await cadastros.CriarPlanoInicialAsync(ct);
        if (!r.Sucesso) return Traducao.Acao(r, string.Empty, Campos);
        return ResultadoDaAcao.Feito(r.Valor == 0 ? "O plano de contas já estava carregado: nada mudou." : $"Plano de contas inicial carregado: {r.Valor} itens.");
    }

    /// <summary>
    /// Categoria nova entra sob o grupo de mesmo nome; sem esse grupo, ele nasce junto (B43), no motor e no mesmo salvamento.
    /// O código no plano é o do grupo + o próximo número, dado pelo motor.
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
        return Traducao.Criado(await cadastros.CriarCategoriaNoGrupoAsync(categoria.Grupo ?? string.Empty, categoria.Nome.Trim(), natureza, ct), "Categoria salva.", Campos);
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
        ["nome"] = "Nome", ["Nome"] = "Nome", ["Documento"] = "Documento", ["documento"] = "Documento", ["Codigo"] = "Nome", ["codigo"] = "Nome", ["grupo"] = "Grupo", ["pai"] = "Grupo",
    };
}

/// <summary>
/// Integrações: PIX e dados da clínica por IServicoDeConfiguracaoDoFinanceiro; feriados nacionais pelo calendário e os
/// locais por IServicoDeFeriadosLocais. O e-mail automático não passa por aqui: é configurado no servidor.
/// </summary>
public sealed class IntegracoesSobreOMotor(IServicoDeConfiguracaoDoFinanceiro configuracao, IServicoDeFeriadosLocais feriadosLocais,
    IRelogio relogio, IServiceProvider servicos) : IIntegracoesDaClinica
{
    public async Task<ConfiguracoesDeIntegracao> LerAsync(CancellationToken ct = default)
    {
        var c = await configuracao.ObterAsync(ct);
        return new(new(c.ChavePix, c.NomeDoRecebedor, c.CidadeDoRecebedor), await FeriadosAsync(ct),
            new(c.RazaoSocial, c.NomeDaClinica, c.DocumentoDoRecebedor, c.EnderecoNoRecibo, c.TelefoneDaClinica, c.Cnes, c.CidadeDaClinica, c.UfDaClinica), c.LimiteDeAprovacao);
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
    private static DadosDaConfiguracaoDoFinanceiro Com(ConfiguracaoDoFinanceiroVista c, ChavePixDaClinica? pix = null, DadosDaClinica? clinica = null, (decimal? Valor, bool Mudou) limite = default) => new(
        limite.Mudou ? limite.Valor : c.LimiteDeAprovacao, pix is null ? c.ChavePix : pix.Chave, pix is null ? c.NomeDoRecebedor : pix.NomeDoRecebedor, pix is null ? c.CidadeDoRecebedor : pix.Cidade,
        clinica is null ? c.DocumentoDoRecebedor : clinica.Cnpj, clinica is null ? c.EnderecoNoRecibo : clinica.Endereco,
        c.ToleranciaDeDiasNaConciliacao, c.HorizonteDeRecorrenciaEmMeses, c.LimitesDasFaixasDeAtraso,
        clinica is null ? c.NomeDaClinica : clinica.NomeDeExibicao, clinica is null ? c.RazaoSocial : clinica.RazaoSocial, clinica is null ? c.TelefoneDaClinica : clinica.Telefone,
        // CNES em branco apaga (nulo manteria o atual): sem ele, o lote TISS fica bloqueado, e a tela diz isso.
        clinica is null ? null : clinica.Cnes ?? string.Empty,
        // Cidade e UF em branco apagam (nulo manteria); fora desta tela, ficam como estão.
        clinica is null ? c.CidadeDaClinica : clinica.Cidade ?? string.Empty, clinica is null ? c.UfDaClinica : clinica.Uf ?? string.Empty);

    private static string? Limpo(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public async Task<ResultadoDaAcao> SalvarPixAsync(ChavePixDaClinica pix, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pix);
        var c = await configuracao.ObterAsync(ct);
        var r = await configuracao.SalvarAsync(Com(c, pix: new(Limpo(pix.Chave), Limpo(pix.NomeDoRecebedor), Limpo(pix.Cidade))), ct);
        return Traducao.Acao(r, "Chave PIX salva. Os próximos recibos já saem com ela.",
            new Dictionary<string, string> { ["ChavePix"] = "Chave", ["CidadeDoRecebedor"] = "Cidade" });
    }

    public async Task<ResultadoDaAcao> SalvarAlcadaAsync(decimal? limite, CancellationToken ct = default)
    {
        // Nota 1 da Qualidade (v117): negativo não desliga em silêncio; zero e vazio desligam.
        if (limite < 0) return ResultadoDaAcao.Recusado("Nada foi salvo.", new Dictionary<string, string> { ["Limite"] = "Use um valor acima de zero, ou deixe em branco para desligar." });
        var c = await configuracao.ObterAsync(ct);
        var valor = limite is > 0 ? limite : null;
        var r = await configuracao.SalvarAsync(Com(c, limite: (valor, true)), ct);
        return Traducao.Acao(r, valor is { } v ? $"Alçada salva: contas a pagar acima de {CDML.Web.Design.Formato.Dinheiro(v)} pedem aprovação." : "Alçada desligada: nenhuma conta a pagar pede aprovação.",
            new Dictionary<string, string> { ["LimiteDeAprovacao"] = "Limite" });
    }

    public async Task<ResultadoDaAcao> SalvarClinicaAsync(DadosDaClinica clinica, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(clinica);
        var c = await configuracao.ObterAsync(ct);
        var limpo = new DadosDaClinica(Limpo(clinica.RazaoSocial), Limpo(clinica.NomeDeExibicao), Limpo(clinica.Cnpj), Limpo(clinica.Endereco), Limpo(clinica.Telefone), Limpo(clinica.Cnes),
            Limpo(clinica.Cidade), Limpo(clinica.Uf));
        var r = await configuracao.SalvarAsync(Com(c, clinica: limpo), ct);
        return Traducao.Acao(r, "Dados da clínica salvos. Menu, recibos e mensagens já usam os novos.",
            new Dictionary<string, string>
            {
                ["DocumentoDoRecebedor"] = "Cnpj", ["EnderecoNoRecibo"] = "Endereco", ["NomeDaClinica"] = "NomeDeExibicao", ["TelefoneDaClinica"] = "Telefone", ["cnes"] = "Cnes",
                ["cidadeDaClinica"] = "Cidade", ["ufDaClinica"] = "Uf",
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
