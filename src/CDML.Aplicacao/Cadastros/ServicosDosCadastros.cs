using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Cadastros;

public sealed class ServicoDeContrapartes(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDeContrapartes
{
    public Task<Resultado<Guid>> CriarAsync(DadosDaContraparte dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.EditarCadastros, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var c = Contraparte.Criar(dados.Tipo, dados.Nome, dados.Documento, Agora);
            Preencher(c, dados);
            await ConferirDocumentoUnicoAsync(c, ct).ConfigureAwait(false);
            Dados.Adicionar(c);
            Auditar("contraparte.criada", nameof(Contraparte), c.Id, $"Cadastro de {c.Nome}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return c.Id;
        }, ct);

    public Task<Resultado> AlterarAsync(Guid id, DadosDaContraparte dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.EditarCadastros, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var c = await ObterAsync(Dados.Consultar<Contraparte>().Where(x => x.Id == id), "Cadastro não encontrado.", null, ct).ConfigureAwait(false);
            c.DefinirIdentificacao(dados.Nome, dados.NomeFantasia, dados.Documento);
            Preencher(c, dados);
            await ConferirDocumentoUnicoAsync(c, ct).ConfigureAwait(false);
            Auditar("contraparte.alterada", nameof(Contraparte), c.Id, $"Cadastro de {c.Nome} alterado");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> RegistrarConsentimentoAsync(Guid id, ConsentimentoInformado consentimento, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.EditarCadastros, async () =>
        {
            ArgumentNullException.ThrowIfNull(consentimento);
            var c = await ObterAsync(Dados.Consultar<Contraparte>().Where(x => x.Id == id), "Cadastro não encontrado.", null, ct).ConfigureAwait(false);
            c.DefinirConsentimento(ConsentimentoDeComunicacao.Registrar(consentimento.Email, consentimento.WhatsApp, consentimento.Sms, consentimento.Origem, Autor, Agora));
            var canais = string.Join(", ", new[] { consentimento.Email ? "e-mail" : null, consentimento.WhatsApp ? "WhatsApp" : null, consentimento.Sms ? "SMS" : null }.Where(x => x is not null));
            Auditar("contraparte.consentimento", nameof(Contraparte), c.Id, $"Consentimento de {c.Nome}: {(canais.Length == 0 ? "nenhum canal" : canais)}", consentimento.Origem);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> DefinirAtivaAsync(Guid id, bool ativa, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.EditarCadastros, async () =>
        {
            var c = await ObterAsync(Dados.Consultar<Contraparte>().Where(x => x.Id == id), "Cadastro não encontrado.", null, ct).ConfigureAwait(false);
            if (ativa)
            {
                c.Ativar();
            }
            else
            {
                c.Desativar();
            }

            // Segurança (decisão do dono, 19/11): paciente desativado perde o portal no mesmo salvamento. Reativar o cadastro não
            // religa o portal: a recepção gera uma senha nova quando for o caso.
            var portalDesligado = !ativa && c.Tipo == TipoDeContraparte.Paciente
                && await CDML.Aplicacao.Portal.PortalSaiComOCadastro.DesligarAsync(Dados, c.Id, ct).ConfigureAwait(false);
            Auditar(ativa ? "contraparte.ativada" : "contraparte.desativada", nameof(Contraparte), c.Id,
                $"{c.Nome} {(ativa ? "reativado" : "desativado")}{(portalDesligado ? "; o acesso ao portal foi desligado" : string.Empty)}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<Pagina<ItemDeContraparte>> ListarAsync(FiltroDeContrapartes filtro, CancellationToken ct = default)
    {
        ExigirVer();
        ArgumentNullException.ThrowIfNull(filtro);
        var q = Dados.Ler<Contraparte>();
        if (!filtro.IncluirInativas)
        {
            q = q.Where(c => c.Ativa);
        }

        if (filtro.Tipo is { } tipo)
        {
            q = q.Where(c => c.Tipo == tipo);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Busca))
        {
            var termo = filtro.Busca.Trim().ToUpperInvariant();
            var doc = DocumentoFiscal.Limpar(filtro.Busca);
#pragma warning disable CA1304, CA1311, CA1862 // Expressão traduzida para SQL (upper do PostgreSQL), não roda em .NET.
            q = q.Where(c => c.Nome.ToUpper().Contains(termo) || (c.NomeFantasia != null && c.NomeFantasia.ToUpper().Contains(termo)) || (doc.Length >= 3 && c.Documento != null && c.Documento.Contains(doc)));
#pragma warning restore CA1304, CA1311, CA1862
        }

        var total = await Dados.ContarAsync(q, ct).ConfigureAwait(false);
        var tamanho = Math.Clamp(filtro.TamanhoDaPagina, 1, 200);
        var pagina = Math.Max(1, filtro.Pagina);
        var itens = await Dados.ListarAsync(q.OrderBy(c => c.Nome).Skip((pagina - 1) * tamanho).Take(tamanho), ct).ConfigureAwait(false);
        return new Pagina<ItemDeContraparte>(
            itens.Select(c => new ItemDeContraparte(c.Id, c.Tipo, c.Nome, c.NomeFantasia, c.DocumentoFormatado, c.Email, c.Telefone, c.Ativa, c.Consentimento.Email, c.Consentimento.WhatsApp, c.Consentimento.Sms)).ToList(),
            total,
            pagina,
            tamanho);
    }

    public async Task<DetalheDaContraparte?> ObterAsync(Guid id, CancellationToken ct = default)
    {
        ExigirVer();
        var c = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(x => x.Id == id), ct).ConfigureAwait(false);
        return c is null
            ? null
            : new DetalheDaContraparte(c.Id, c.Tipo, c.Nome, c.NomeFantasia, c.TipoDeDocumento, c.DocumentoFormatado, c.Email, c.Telefone, c.Endereco, c.Observacao, c.PrazoDeRecebimentoEmDias,
                c.Consentimento.Email, c.Consentimento.WhatsApp, c.Consentimento.Sms, c.Consentimento.Origem, c.Consentimento.RegistradoEm, c.Consentimento.RegistradoPor, c.Ativa, c.CriadaEm);
    }

    public async Task<IReadOnlyList<OpcaoDeLista>> BuscarOpcoesAsync(string? texto, TipoDeContraparte? tipo, CancellationToken ct = default)
    {
        var lista = await ListarAsync(new FiltroDeContrapartes(texto, tipo, false, 1, 20), ct).ConfigureAwait(false);
        return lista.Itens.Select(c => new OpcaoDeLista(c.Id, c.Nome, c.DocumentoFormatado)).ToList();
    }

    private static void Preencher(Contraparte c, DadosDaContraparte dados)
    {
        c.DefinirIdentificacao(dados.Nome, dados.NomeFantasia, dados.Documento);
        c.DefinirContato(dados.Email, dados.Telefone, dados.Endereco);
        c.DefinirObservacao(dados.Observacao);
        if (dados.PrazoDeRecebimentoEmDias is not null || c.Tipo != TipoDeContraparte.Convenio)
        {
            c.DefinirPrazoDeRecebimento(dados.PrazoDeRecebimentoEmDias ?? c.PrazoDeRecebimentoEmDias);
        }
    }

    private async Task ConferirDocumentoUnicoAsync(Contraparte c, CancellationToken ct)
    {
        if (c.Documento is null)
        {
            return;
        }

        var outro = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(x => x.Documento == c.Documento && x.Tipo == c.Tipo && x.Id != c.Id).Select(x => x.Nome), ct).ConfigureAwait(false);
        if (outro is not null)
        {
            throw new RegraVioladaException($"Este documento já está no cadastro de {outro}: use o cadastro existente.", "documento");
        }
    }
}

public sealed class ServicoDeCadastrosFinanceiros(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDeCadastrosFinanceiros
{
    public Task<Resultado<Guid>> CriarContaAsync(DadosDaContaFinanceira dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Configurar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var conta = ContaFinanceira.Criar(dados.Nome, dados.Tipo, dados.SaldoInicial, dados.DataDoSaldoInicial, Agora);
            conta.DefinirDadosBancarios(dados.Banco, dados.Agencia, dados.Numero);
            conta.DefinirVencimentoDaFatura(dados.DiaDeVencimentoDaFatura);
            Dados.Adicionar(conta);
            Auditar("conta.criada", nameof(ContaFinanceira), conta.Id, $"Conta {conta.Nome} criada com saldo inicial de {Moeda(conta.SaldoInicial)} em {conta.DataDoSaldoInicial:dd/MM/yyyy}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return conta.Id;
        }, ct);

    public Task<Resultado> AlterarContaAsync(Guid id, DadosDaContaFinanceira dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Configurar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var conta = await ObterAsync(Dados.Consultar<ContaFinanceira>().Where(c => c.Id == id), "Conta não encontrada.", null, ct).ConfigureAwait(false);
            if (conta.Tipo != dados.Tipo)
            {
                throw new RegraVioladaException("O tipo da conta não muda depois de criada: crie outra conta.", "tipo");
            }

            if (conta.SaldoInicial != dados.SaldoInicial || conta.DataDoSaldoInicial != dados.DataDoSaldoInicial)
            {
                if (await Dados.ExisteAsync(Dados.Ler<Movimento>().Where(m => m.ContaFinanceiraId == id), ct).ConfigureAwait(false))
                {
                    throw new RegraVioladaException("A conta já tem movimento: o saldo inicial não muda mais. Corrija com um ajuste.", "saldoInicial");
                }

                conta.DefinirSaldoInicial(dados.SaldoInicial, dados.DataDoSaldoInicial);
            }

            conta.Renomear(dados.Nome);
            conta.DefinirDadosBancarios(dados.Banco, dados.Agencia, dados.Numero);
            conta.DefinirVencimentoDaFatura(dados.DiaDeVencimentoDaFatura);
            Auditar("conta.alterada", nameof(ContaFinanceira), conta.Id, $"Conta {conta.Nome} alterada");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> DefinirContaAtivaAsync(Guid id, bool ativa, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Configurar, async () =>
        {
            var conta = await ObterAsync(Dados.Consultar<ContaFinanceira>().Where(c => c.Id == id), "Conta não encontrada.", null, ct).ConfigureAwait(false);
            if (ativa)
            {
                conta.Ativar();
            }
            else
            {
                if (await Dados.ExisteAsync(Dados.Ler<SessaoDeCaixa>().Where(s => s.ContaFinanceiraId == id && s.FechadaEm == null), ct).ConfigureAwait(false))
                {
                    throw new RegraVioladaException("Este caixa está aberto: feche-o antes de desativar a conta.", "conta");
                }

                conta.Desativar();
            }

            Auditar(ativa ? "conta.ativada" : "conta.desativada", nameof(ContaFinanceira), conta.Id, $"Conta {conta.Nome} {(ativa ? "reativada" : "desativada")}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<IReadOnlyList<ItemDeContaFinanceira>> ListarContasAsync(bool incluirInativas = false, CancellationToken ct = default)
    {
        ExigirVer();
        var q = Dados.Ler<ContaFinanceira>();
        if (!incluirInativas)
        {
            q = q.Where(c => c.Ativa);
        }

        var lista = await Dados.ListarAsync(
            q.OrderBy(c => c.Tipo).ThenBy(c => c.Nome).Select(c => new
            {
                Conta = c,
                Soma = Dados.Ler<Movimento>().Where(m => m.ContaFinanceiraId == c.Id).Sum(m => (decimal?)m.Valor) ?? 0m,
            }),
            ct).ConfigureAwait(false);
        return lista.Select(x => new ItemDeContaFinanceira(x.Conta.Id, x.Conta.Nome, x.Conta.Tipo, x.Conta.Banco, x.Conta.Agencia, x.Conta.Numero, x.Conta.SaldoInicial, x.Conta.DataDoSaldoInicial,
            x.Conta.SaldoInicial + x.Soma, x.Conta.DiaDeVencimentoDaFatura, x.Conta.Ativa)).ToList();
    }

    public Task<Resultado<int>> CriarPlanoInicialAsync(CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Configurar, async () =>
        {
            var existentes = await Dados.ListarAsync(Dados.Ler<Categoria>().Select(c => new { c.Codigo, c.Id }), ct).ConfigureAwait(false);
            var porCodigo = existentes.ToDictionary(c => c.Codigo, c => c.Id);
            var criadasAgora = new Dictionary<string, Categoria>();
            var criadas = 0;
            foreach (var item in PlanoDeContasInicial.Itens)
            {
                if (porCodigo.ContainsKey(item.Codigo))
                {
                    continue;
                }

                Categoria? pai = null;
                if (item.CodigoDoPai is { } codigoDoPai)
                {
                    if (!criadasAgora.TryGetValue(codigoDoPai, out pai))
                    {
                        pai = await Dados.PrimeiroAsync(Dados.Ler<Categoria>().Where(c => c.Codigo == codigoDoPai), ct).ConfigureAwait(false);
                    }

                    if (pai is null || pai.AceitaLancamento)
                    {
                        continue;
                    }
                }

                var categoria = Categoria.Criar(item.Codigo, item.Nome, item.Natureza, pai, item.AceitaLancamento, item.Papel);
                Dados.Adicionar(categoria);
                criadasAgora[item.Codigo] = categoria;
                criadas++;
            }

            var formas = (await Dados.ListarAsync(Dados.Ler<FormaDePagamento>().Select(f => f.Nome), ct).ConfigureAwait(false)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var (nome, tipo) in PlanoDeContasInicial.FormasDePagamento.Where(f => !formas.Contains(f.Nome)))
            {
                Dados.Adicionar(FormaDePagamento.Criar(nome, tipo));
                criadas++;
            }

            if (criadas > 0)
            {
                Auditar("plano.inicial", nameof(Categoria), null, $"Plano de contas inicial: {criadas} itens criados");
                await Dados.SalvarAsync(ct).ConfigureAwait(false);
            }

            return criadas;
        }, ct);

    public Task<Resultado<Guid>> CriarCategoriaAsync(DadosDaCategoria dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Configurar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            Categoria? pai = null;
            if (dados.PaiId is { } paiId)
            {
                pai = await ObterAsync(Dados.Ler<Categoria>().Where(c => c.Id == paiId), "Grupo não encontrado.", "pai", ct).ConfigureAwait(false);
            }

            var codigo = string.IsNullOrWhiteSpace(dados.Codigo) ? await ProximoCodigoDeCategoriaAsync(pai, ct).ConfigureAwait(false) : dados.Codigo;
            var c = Categoria.Criar(codigo, dados.Nome, dados.Natureza, pai, dados.AceitaLancamento);
            if (await Dados.ExisteAsync(Dados.Ler<Categoria>().Where(x => x.Codigo == c.Codigo), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException($"Já existe uma categoria com o código {c.Codigo}.", "codigo");
            }

            Dados.Adicionar(c);
            Auditar("categoria.criada", nameof(Categoria), c.Id, $"Categoria {c.Codigo} {c.Nome}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return c.Id;
        }, ct);

    public Task<Resultado<Guid>> CriarCategoriaNoGrupoAsync(string nomeDoGrupo, string nome, NaturezaDaCategoria natureza, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Configurar, async () =>
        {
            var grupo = (nomeDoGrupo ?? string.Empty).Trim();
            if (grupo.Length == 0)
            {
                throw new RegraVioladaException("Escreva o grupo (por exemplo, Ocupação): se ele ainda não existe, nasce junto.", "grupo");
            }

            var grupos = await Dados.ListarAsync(Dados.Consultar<Categoria>().Where(c => !c.AceitaLancamento && c.Natureza == natureza), ct).ConfigureAwait(false);
            var pai = grupos.FirstOrDefault(c => string.Equals(c.Nome, grupo, StringComparison.OrdinalIgnoreCase));
            if (pai is null)
            {
                pai = Categoria.Criar(await ProximoCodigoDeCategoriaAsync(null, ct).ConfigureAwait(false), grupo, natureza, null, aceitaLancamento: false);
                Dados.Adicionar(pai);
                Auditar("categoria.grupo-criado", nameof(Categoria), pai.Id, $"Grupo {pai.Codigo} {pai.Nome} ({(natureza == NaturezaDaCategoria.Receita ? "receita" : "despesa")})");
            }

            var codigo = await ProximoCodigoAsync(pai, ct).ConfigureAwait(false);
            var c = Categoria.Criar(codigo, nome, natureza, pai, aceitaLancamento: true);
            Dados.Adicionar(c);
            Auditar("categoria.criada", nameof(Categoria), c.Id, $"Categoria {c.Codigo} {c.Nome}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return c.Id;
        }, ct);

    /// <summary>O próximo código sob o grupo; com o grupo recém-criado (ainda não salvo), o primeiro filho dele.</summary>
    private async Task<string> ProximoCodigoAsync(Categoria pai, CancellationToken ct) =>
        await Dados.ExisteAsync(Dados.Ler<Categoria>().Where(x => x.Id == pai.Id), ct).ConfigureAwait(false)
            ? await ProximoCodigoDeCategoriaAsync(pai, ct).ConfigureAwait(false)
            : $"{pai.Codigo}.01";

    public Task<Resultado> AlterarCategoriaAsync(Guid id, string codigo, string nome, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Configurar, async () =>
        {
            var c = await ObterAsync(Dados.Consultar<Categoria>().Where(x => x.Id == id), "Categoria não encontrada.", null, ct).ConfigureAwait(false);
            c.Alterar(codigo, nome);
            if (await Dados.ExisteAsync(Dados.Ler<Categoria>().Where(x => x.Codigo == c.Codigo && x.Id != id), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException($"Já existe uma categoria com o código {c.Codigo}.", "codigo");
            }

            Auditar("categoria.alterada", nameof(Categoria), c.Id, $"Categoria {c.Codigo} {c.Nome}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> DefinirCategoriaAtivaAsync(Guid id, bool ativa, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Configurar, async () =>
        {
            var c = await ObterAsync(Dados.Consultar<Categoria>().Where(x => x.Id == id), "Categoria não encontrada.", null, ct).ConfigureAwait(false);
            if (ativa)
            {
                c.Ativar();
            }
            else
            {
                c.Desativar();
            }

            Auditar(ativa ? "categoria.ativada" : "categoria.desativada", nameof(Categoria), c.Id, $"Categoria {c.Codigo} {c.Nome}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<IReadOnlyList<NoDoPlanoDeContas>> ListarPlanoDeContasAsync(bool incluirInativas = false, CancellationToken ct = default)
    {
        ExigirVer();
        var q = Dados.Ler<Categoria>();
        if (!incluirInativas)
        {
            q = q.Where(c => c.Ativa);
        }

        var lista = await Dados.ListarAsync(q, ct).ConfigureAwait(false);
        return lista
            .OrderBy(c => string.Join('.', c.Codigo.Split('.').Select(p => p.PadLeft(6, '0'))), StringComparer.Ordinal)
            .Select(c => new NoDoPlanoDeContas(c.Id, c.Codigo, c.Nome, c.Natureza, c.PaiId, c.Codigo.Split('.').Length, c.AceitaLancamento, c.Papel, c.Ativa))
            .ToList();
    }

    public Task<Resultado<Guid>> CriarCentroDeCustoAsync(DadosDoCentroDeCusto dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Configurar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var codigo = string.IsNullOrWhiteSpace(dados.Codigo) ? await ProximoCodigoDeCentroAsync(ct).ConfigureAwait(false) : dados.Codigo;
            var c = CentroDeCusto.Criar(codigo, dados.Nome);
            if (await Dados.ExisteAsync(Dados.Ler<CentroDeCusto>().Where(x => x.Codigo == c.Codigo), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException($"Já existe um centro de custo com o código {c.Codigo}.", "codigo");
            }

            Dados.Adicionar(c);
            Auditar("centro.criado", nameof(CentroDeCusto), c.Id, $"Centro de custo {c.Codigo} {c.Nome}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return c.Id;
        }, ct);

    public Task<Resultado> AlterarCentroDeCustoAsync(Guid id, DadosDoCentroDeCusto dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Configurar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var c = await ObterAsync(Dados.Consultar<CentroDeCusto>().Where(x => x.Id == id), "Centro de custo não encontrado.", null, ct).ConfigureAwait(false);
            c.Alterar(string.IsNullOrWhiteSpace(dados.Codigo) ? c.Codigo : dados.Codigo, dados.Nome);
            Auditar("centro.alterado", nameof(CentroDeCusto), c.Id, $"Centro de custo {c.Codigo} {c.Nome}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> DefinirCentroDeCustoAtivoAsync(Guid id, bool ativo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Configurar, async () =>
        {
            var c = await ObterAsync(Dados.Consultar<CentroDeCusto>().Where(x => x.Id == id), "Centro de custo não encontrado.", null, ct).ConfigureAwait(false);
            if (ativo)
            {
                c.Ativar();
            }
            else
            {
                c.Desativar();
            }

            Auditar(ativo ? "centro.ativado" : "centro.desativado", nameof(CentroDeCusto), c.Id, $"Centro de custo {c.Codigo} {c.Nome}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<IReadOnlyList<ItemDeCentroDeCusto>> ListarCentrosDeCustoAsync(bool incluirInativos = false, CancellationToken ct = default)
    {
        ExigirVer();
        var q = Dados.Ler<CentroDeCusto>();
        if (!incluirInativos)
        {
            q = q.Where(c => c.Ativo);
        }

        return await Dados.ListarAsync(q.OrderBy(c => c.Codigo).Select(c => new ItemDeCentroDeCusto(c.Id, c.Codigo, c.Nome, c.Ativo)), ct).ConfigureAwait(false);
    }

    public Task<Resultado<Guid>> CriarFormaDePagamentoAsync(DadosDaFormaDePagamento dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Configurar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var f = FormaDePagamento.Criar(dados.Nome, dados.Tipo);
            Dados.Adicionar(f);
            Auditar("forma.criada", nameof(FormaDePagamento), f.Id, $"Forma de pagamento {f.Nome}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return f.Id;
        }, ct);

    public Task<Resultado> DefinirFormaDePagamentoAtivaAsync(Guid id, bool ativa, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Configurar, async () =>
        {
            var f = await ObterAsync(Dados.Consultar<FormaDePagamento>().Where(x => x.Id == id), "Forma de pagamento não encontrada.", null, ct).ConfigureAwait(false);
            if (ativa)
            {
                f.Ativar();
            }
            else
            {
                f.Desativar();
            }

            Auditar(ativa ? "forma.ativada" : "forma.desativada", nameof(FormaDePagamento), f.Id, $"Forma de pagamento {f.Nome}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<IReadOnlyList<ItemDeFormaDePagamento>> ListarFormasDePagamentoAsync(bool incluirInativas = false, CancellationToken ct = default)
    {
        ExigirVer();
        var q = Dados.Ler<FormaDePagamento>();
        if (!incluirInativas)
        {
            q = q.Where(c => c.Ativa);
        }

        return await Dados.ListarAsync(q.OrderBy(c => c.Nome).Select(c => new ItemDeFormaDePagamento(c.Id, c.Nome, c.Tipo, c.Ativa)), ct).ConfigureAwait(false);
    }

    /// <summary>Próximo código: dentro do grupo, o maior filho + 1 com dois dígitos ("7.05"); sem grupo, o maior raiz + 1 ("10").</summary>
    private async Task<string> ProximoCodigoDeCategoriaAsync(Categoria? pai, CancellationToken ct)
    {
        var paiId = pai?.Id;
        var irmaos = await Dados.ListarAsync(Dados.Ler<Categoria>().Where(c => c.PaiId == paiId).Select(c => c.Codigo), ct).ConfigureAwait(false);
        var maior = irmaos.Select(c => int.TryParse(c.Split('.')[^1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0).DefaultIfEmpty(0).Max();
        if (pai is null)
        {
            // B43: grupo criado à mão nunca usa o código de um grupo do plano inicial; assim o plano inicial ainda entra inteiro depois.
            maior = Math.Max(maior, PlanoDeContasInicial.Itens.Where(i => i.CodigoDoPai is null)
                .Select(i => int.TryParse(i.Codigo, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0).DefaultIfEmpty(0).Max());
        }

        var proximo = maior + 1;
        return pai is null
            ? proximo.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : $"{pai.Codigo}.{proximo.ToString("00", System.Globalization.CultureInfo.InvariantCulture)}";
    }

    /// <summary>Próximo código de centro de custo: "CC" + o maior número já usado + 1, com dois dígitos ("CC03").</summary>
    private async Task<string> ProximoCodigoDeCentroAsync(CancellationToken ct)
    {
        var codigos = await Dados.ListarAsync(Dados.Ler<CentroDeCusto>().Select(c => c.Codigo), ct).ConfigureAwait(false);
        var maior = codigos.Where(c => c.StartsWith("CC", StringComparison.OrdinalIgnoreCase))
            .Select(c => int.TryParse(c[2..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0).DefaultIfEmpty(0).Max();
        return "CC" + (maior + 1).ToString("00", System.Globalization.CultureInfo.InvariantCulture);
    }
}
