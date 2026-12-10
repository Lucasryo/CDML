using CDML.Aplicacao.Financeiro.Contas;
using CDML.Aplicacao.Financeiro.Notas;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using CategoriaDoMotor = CDML.Dominio.Cadastros.Categoria;
using ContraparteDoMotor = CDML.Dominio.Cadastros.Contraparte;
using TipoDoMotor = CDML.Dominio.Cadastros.TipoDeContraparte;

namespace CDML.Web.Previa;

/// <summary>Rodada v84 na prévia: as contas simples e as notas fiscais no motor de verdade, sobre os mesmos dados fictícios (semente em BalcaoDaPrevia).</summary>
public sealed partial class RecepcaoDaPrevia
{
    public IContasSimplesNaTela ContasSimples(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        var motor = new ContasSimplesSobreOMotor(new ServicoDasContasSimples(dados, usuario, relogio, new ServicoDeTitulos(dados, usuario, relogio, _calendario),
            new ServicoDeMovimentos(dados, usuario, relogio, _calendario),
            new CDML.Aplicacao.Recepcao.ServicoDoBalcao(dados, usuario, relogio, _calendario, Pix(sp))));
        return new ContasSimplesDaPrevia(motor, dados, sp.GetRequiredService<BancoDaPrevia>(), relogio);
    }

    /// <summary>O recibo formal das contas simples sobre os mesmos dados delas (o motor de produção, não a lista antiga da prévia).</summary>
    public IReciboDaConta ReciboDaConta(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new ContasAReceberSobreOMotor(new ConsultasDoFinanceiro(dados, usuario, relogio), new ServicoDeMovimentos(dados, usuario, relogio, _calendario),
            new ServicoDeTitulos(dados, usuario, relogio, _calendario), new ServicoDeRecibos(dados, usuario, relogio, Pix(sp)),
            new CDML.Aplicacao.Cadastros.ServicoDeCadastrosFinanceiros(dados, usuario, relogio), relogio, new LeiturasDoPainel(dados, usuario, relogio, _calendario));
    }

    public INotasFiscaisNaTela NotasFiscais(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new NotasFiscaisSobreOMotor(new ServicoDeNotasFiscais(dados, usuario, relogio, ArquivosEmMemoria),
            new ServicoDeAnexos(dados, usuario, relogio, ArquivosEmMemoria));
    }

    /// <summary>
    /// Contas a receber na prévia: a lista nova (contas simples) mostra as contas do motor, e as ações do detalhe (Recibo, Estornar,
    /// Cancelar) vêm desta porta, que na prévia antiga só conhece as contas dela. Aqui, o Id que é do motor (parcela, movimento ou
    /// título) vai ao <see cref="ContasAReceberSobreOMotor"/> sobre os mesmos dados (o da clínica); o resto segue a prévia antiga.
    /// </summary>
    public IContasAReceber ContasAReceber(IServiceProvider sp, IContasAReceber antiga)
    {
        var (memoria, usuario, relogio) = Partes(sp);
        var dados = new DadosComParcelas(memoria);
        var motor = new ContasAReceberSobreOMotor(new ConsultasDoFinanceiro(dados, usuario, relogio), new ServicoDeMovimentos(dados, usuario, relogio, _calendario),
            new ServicoDeTitulos(dados, usuario, relogio, _calendario), new ServicoDeRecibos(dados, usuario, relogio, Pix(sp)),
            new CDML.Aplicacao.Cadastros.ServicoDeCadastrosFinanceiros(dados, usuario, relogio), relogio, new LeiturasDoPainel(dados, usuario, relogio, _calendario));
        return new ContasAReceberDaPreviaEDoMotor(antiga, motor, memoria);
    }

    /// <summary>
    /// Os dados da prévia com a tabela das parcelas: a memória guarda os títulos (com as parcelas dentro), e as leituras do motor
    /// (BaseDeLeitura, recibos) consultam as parcelas como tabela, como no banco. Só para esta porta; o resto não muda.
    /// </summary>
    private sealed class DadosComParcelas(DadosEmMemoria memoria) : CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro
    {
        public IQueryable<T> Consultar<T>() where T : class => typeof(T) == typeof(Parcela) ? Parcelas<T>() : memoria.Consultar<T>();
        public IQueryable<T> Ler<T>() where T : class => typeof(T) == typeof(Parcela) ? Parcelas<T>() : memoria.Ler<T>();
        public void Adicionar<T>(T entidade) where T : class => memoria.Adicionar(entidade);
        public IReadOnlyList<T> Pendentes<T>() where T : class => memoria.Pendentes<T>();
        public void Remover<T>(T entidade) where T : class => memoria.Remover(entidade);
        public Task<List<T>> ListarAsync<T>(IQueryable<T> consulta, CancellationToken ct = default) => memoria.ListarAsync(consulta, ct);
        public Task<T?> PrimeiroAsync<T>(IQueryable<T> consulta, CancellationToken ct = default) => memoria.PrimeiroAsync(consulta, ct);
        public Task<int> ContarAsync<T>(IQueryable<T> consulta, CancellationToken ct = default) => memoria.ContarAsync(consulta, ct);
        public Task<bool> ExisteAsync<T>(IQueryable<T> consulta, CancellationToken ct = default) => memoria.ExisteAsync(consulta, ct);
        public Task<decimal> SomarAsync(IQueryable<decimal> consulta, CancellationToken ct = default) => memoria.SomarAsync(consulta, ct);
        public Task SalvarAsync(CancellationToken ct = default) => memoria.SalvarAsync(ct);
        public void Descartar() => memoria.Descartar();

        private IQueryable<T> Parcelas<T>() => memoria.Ler<Titulo>().SelectMany(t => t.Parcelas).Cast<T>().ToList().AsQueryable();
    }

    private sealed class ContasAReceberDaPreviaEDoMotor(IContasAReceber antiga, IContasAReceber motor, DadosEmMemoria dados) : IContasAReceber
    {
        public Task<UltimaVezDoDevedor?> UltimaVezAsync(Guid contraparteId, CancellationToken ct = default) => antiga.UltimaVezAsync(contraparteId, ct);
        public Task<RestoSugerido?> VencimentoDoRestoAsync(Guid parcelaId, DateOnly? data, CancellationToken ct = default) => antiga.VencimentoDoRestoAsync(parcelaId, data, ct);
        public Task<IReadOnlyList<SaldoDoConvenio>> PorConvenioAsync(CancellationToken ct = default) => antiga.PorConvenioAsync(ct);
        public Task<ListaDeTitulos> ListarAsync(FiltroDeTitulos filtro, CancellationToken ct = default) => antiga.ListarAsync(filtro, ct);
        public Task<DetalheDoTitulo?> DetalheAsync(Guid id, CancellationToken ct = default) => DaParcela(id) ? motor.DetalheAsync(id, ct) : antiga.DetalheAsync(id, ct);
        public EfeitoDoRecebimento Simular(TituloAReceber titulo, decimal? valor) => antiga.Simular(titulo, valor);
        public Task<ResultadoDaAcao> RegistrarRecebimentoAsync(ComandoDeRecebimento comando, CancellationToken ct = default) => antiga.RegistrarRecebimentoAsync(comando, ct);
        public Task<ResultadoDaAcao> DesfazerRecebimentoAsync(Guid movimentoId, CancellationToken ct = default) =>
            DoMovimento(movimentoId) ? motor.DesfazerRecebimentoAsync(movimentoId, ct) : antiga.DesfazerRecebimentoAsync(movimentoId, ct);
        public Task<ResultadoDaAcao> CriarAsync(ComandoDeNovoTitulo comando, CancellationToken ct = default) => antiga.CriarAsync(comando, ct);
        public Task<ResultadoDaAcao> EstornarRecebimentoAsync(Guid movimentoId, string? motivo, CancellationToken ct = default) =>
            DoMovimento(movimentoId) ? motor.EstornarRecebimentoAsync(movimentoId, motivo, ct) : antiga.EstornarRecebimentoAsync(movimentoId, motivo, ct);
        public Task<ResultadoDaAcao> CancelarAsync(Guid tituloId, string? motivo, CancellationToken ct = default) =>
            dados.Ler<Titulo>().Any(t => t.Id == tituloId) ? motor.CancelarAsync(tituloId, motivo, ct) : antiga.CancelarAsync(tituloId, motivo, ct);
        public Task<ReciboDoTitulo?> ReciboAsync(Guid id, CancellationToken ct = default) => DaParcela(id) ? motor.ReciboAsync(id, ct) : antiga.ReciboAsync(id, ct);

        private bool DaParcela(Guid id) => dados.Ler<Titulo>().Any(t => t.Parcelas.Any(p => p.Id == id));

        private bool DoMovimento(Guid id) => dados.Ler<Movimento>().Any(m => m.Id == id);
    }

    /// <summary>
    /// A Nova conta escolhe "quem" e a categoria nos cadastros da prévia (BancoDaPrevia, a semente antiga), que o motor das contas não
    /// conhece: sem esta ponte, a conta nova era recusada ("quem") só na prévia. Aqui o cadastro escolhido entra nos dados do motor (o
    /// mesmo nome e documento; uma vez só) e a categoria é a do motor com o mesmo nome (sem ela, vale a sugerida). Só na prévia.
    /// </summary>
    private sealed class ContasSimplesDaPrevia(IContasSimplesNaTela motor, DadosEmMemoria dados, BancoDaPrevia banco, CDML.Aplicacao.Portas.IRelogio relogio)
        : IContasSimplesNaTela
    {
        private static readonly Dictionary<Guid, Guid> Pontes = [];

        public Task<ListaDasContas> ListarAsync(FiltroDasContas filtro, CancellationToken ct = default) =>
            motor.ListarAsync(filtro with { CategoriaId = filtro.CategoriaId is { } c ? CategoriaNoMotor(c) ?? c : null }, ct);

        public Task<SugestaoDaConta> SugerirAsync(NaturezaDoTitulo natureza, Guid? quemId, CancellationToken ct = default) =>
            motor.SugerirAsync(natureza, quemId is { } q ? QuemNoMotor(q) : null, ct);

        public Task<ContaParecida?> ParecidaAsync(Guid quemId, decimal valor, DateOnly vencimento, CancellationToken ct = default) =>
            motor.ParecidaAsync(QuemNoMotor(quemId), valor, vencimento, ct);

        public Task<ResultadoDaAcao> CriarAsync(ContaNova conta, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(conta);
            var categoria = conta.CategoriaId is { } c ? CategoriaNoMotor(c) : null;
            return motor.CriarAsync(conta with { QuemId = QuemNoMotor(conta.QuemId), CategoriaId = categoria }, ct);
        }

        public Task<ResultadoDaAcao> PagarAsync(Guid parcelaId, Guid chave, Guid? formaId = null, DateOnly? data = null, decimal? valor = null, CancellationToken ct = default) =>
            motor.PagarAsync(parcelaId, chave, formaId, data, valor, ct);

        public Task<ResultadoDaAcao> DesfazerAsync(Guid movimentoId, string? motivo = null, CancellationToken ct = default) => motor.DesfazerAsync(movimentoId, motivo, ct);

        public Task<TrocaNaConta> FormasParaTrocarAsync(Guid movimentoId, CancellationToken ct = default) => motor.FormasParaTrocarAsync(movimentoId, ct);

        public Task<ResultadoDaAcao> TrocarFormaAsync(Guid movimentoId, Guid? formaId, string? motivo, CancellationToken ct = default) =>
            motor.TrocarFormaAsync(movimentoId, formaId, motivo, ct);

        private Guid QuemNoMotor(Guid quemId)
        {
            if (dados.Ler<ContraparteDoMotor>().Any(x => x.Id == quemId)) return quemId;
            lock (Pontes)
            {
                if (Pontes.TryGetValue(quemId, out var ja) && dados.Ler<ContraparteDoMotor>().Any(x => x.Id == ja)) return ja;
                Contraparte? daPrevia;
                lock (banco.Trava) daPrevia = banco.Contrapartes.FirstOrDefault(x => x.Id == quemId);
                if (daPrevia is null) return quemId; // o motor recusa com a frase dele
                var igual = dados.Ler<ContraparteDoMotor>().FirstOrDefault(x => x.Nome == daPrevia.Nome);
                var id = igual?.Id ?? dados.Por(ContraparteDoMotor.Criar(TipoNoMotor(daPrevia), daPrevia.Nome, null, relogio.Agora)).Id;
                Pontes[quemId] = id;
                return id;
            }
        }

        private Guid? CategoriaNoMotor(Guid categoriaId)
        {
            if (dados.Ler<CategoriaDoMotor>().Any(x => x.Id == categoriaId)) return categoriaId;
            string? nome;
            lock (banco.Trava) nome = banco.Categorias.FirstOrDefault(x => x.Id == categoriaId)?.Nome;
            return nome is null ? null : dados.Ler<CategoriaDoMotor>().FirstOrDefault(x => x.Nome == nome)?.Id;
        }

        private static TipoDoMotor TipoNoMotor(Contraparte c) => c.Tipo switch
        {
            TipoDeCadastro.Paciente => TipoDoMotor.Paciente,
            TipoDeCadastro.Convenio => TipoDoMotor.Convenio,
            TipoDeCadastro.Fornecedor => TipoDoMotor.Fornecedor,
            TipoDeCadastro.Profissional => TipoDoMotor.Profissional,
            _ => c.Paciente ? TipoDoMotor.Paciente : TipoDoMotor.Outro,
        };
    }
}
