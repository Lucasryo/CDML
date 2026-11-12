using System.Collections.Concurrent;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Infraestrutura.Persistencia.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Banco;

public class PluralTests
{
    [Theory]
    [InlineData(1, "1 conta a pagar vencida")]
    [InlineData(3, "3 contas a pagar vencidas")]
    [InlineData(0, "0 contas a pagar vencidas")]
    [InlineData(1200, "1.200 contas a pagar vencidas")]
    public void Contagem_usa_singular_so_para_um(int quantidade, string esperado)
    {
        Plural.Contagem(quantidade, "conta a pagar vencida", "contas a pagar vencidas").Should().Be(esperado);
    }

    [Fact]
    public void Palavra_concorda_com_o_numero()
    {
        Plural.Palavra(1, "aguarda", "aguardam").Should().Be("aguarda");
        Plural.Palavra(2, "aguarda", "aguardam").Should().Be("aguardam");
    }
}

public class AcabamentoTests
{
    [FatoComBanco]
    public async Task Pendencias_e_proximo_passo_saem_no_singular_e_no_plural_sem_parenteses()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        await a.ContaAsync("Banco Fictício · movimento");
        var fornecedor = await a.ContraparteAsync("Fornecedor Exemplo", TipoDeContraparte.Fornecedor);
        var categoria = await a.CategoriaAsync("7.01");
        await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, fornecedor, "Primeira", null, categoria, new DateOnly(2026, 11, 1), [new ParcelaInformada(80m, new DateOnly(2026, 11, 3))]));

        var um = await a.Servico<IConsultasDoFinanceiro>().ObterPainelAsync();
        var pagar = um.Pendencias.Single(p => p.Tipo == TiposDePendencia.PagarVencidas);
        pagar.Frase.Should().Be("1 conta a pagar vencida em 03/11.");
        um.Passo!.Frase.Should().Be(pagar.Frase);

        await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, fornecedor, "Segunda", null, categoria, new DateOnly(2026, 11, 1), [new ParcelaInformada(50m, new DateOnly(2026, 11, 5))]));
        var dois = await a.Servico<IConsultasDoFinanceiro>().ObterPainelAsync();
        dois.Pendencias.Single(p => p.Tipo == TiposDePendencia.PagarVencidas).Frase.Should().Be("2 contas a pagar vencidas, a mais antiga em 03/11.");
        dois.Pendencias.Should().OnlyContain(p => !p.Frase.Contains("(s)", StringComparison.Ordinal));
    }

    [FatoComBanco]
    public async Task Feriados_locais_DoAno_nao_bloqueia_num_contexto_de_uma_thread_so()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        (await a.Servico<IServicoDeFeriadosLocais>().IncluirAsync(new DadosDoFeriadoLocal(new DateOnly(2026, 11, 25), "Aniversário da cidade fictícia"))).Sucesso.Should().BeTrue();

        // Leitor novo, ainda sem nada em memória: a primeira pergunta vai ao banco, dentro do contexto de uma thread só.
        var leitor = new FeriadosLocaisDoBanco(a.Escopos);
        var (terminou, erro, feriados) = ContextoDeUmaThread.Rodar(() => leitor.DoAno(2026), TimeSpan.FromSeconds(20));
        terminou.Should().BeTrue("DoAno não pode esperar tarefa assíncrona presa no contexto (travava o renderizador do Blazor)");
        erro.Should().BeNull();
        feriados.Should().ContainSingle(f => f.Data == new DateOnly(2026, 11, 25) && !f.Nacional);

        // Depois da recarga assíncrona (o que o cadastro faz ao incluir ou remover), a leitura continua só na memória.
        await leitor.RecarregarAsync();
        ContextoDeUmaThread.Rodar(() => leitor.DoAno(2027), TimeSpan.FromSeconds(5)).Terminou.Should().BeTrue();

        // Remover pelo cadastro recarrega o leitor registrado.
        var id = (await a.Servico<IServicoDeFeriadosLocais>().ListarAsync(2026)).Single().Id;
        (await a.Servico<IServicoDeFeriadosLocais>().RemoverAsync(id)).Sucesso.Should().BeTrue();
        var registrado = a.Servico<IFeriadosLocaisCadastrados>();
        ContextoDeUmaThread.Rodar(() => registrado.DoAno(2026), TimeSpan.FromSeconds(5)).Resultado.Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task Carga_na_partida_le_os_feriados_antes_da_primeira_pergunta()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        (await a.Servico<IServicoDeFeriadosLocais>().IncluirAsync(new DadosDoFeriadoLocal(new DateOnly(2026, 12, 8), "Padroeira fictícia"))).Sucesso.Should().BeTrue();
        var leitor = new FeriadosLocaisDoBanco(a.Escopos);
        await new CargaDosFeriadosLocais(leitor, Microsoft.Extensions.Logging.Abstractions.NullLogger<CargaDosFeriadosLocais>.Instance).StartAsync(CancellationToken.None);
        leitor.DoAno(2026).Should().ContainSingle(f => f.Nome == "Padroeira fictícia");
    }

    /// <summary>
    /// Contexto de sincronização de uma thread só, como o renderizador do Blazor: o que for postado
    /// só roda depois que a ação termina. Quem esperar uma continuação postada aqui trava.
    /// </summary>
    private sealed class ContextoDeUmaThread : SynchronizationContext
    {
        private readonly BlockingCollection<(SendOrPostCallback Acao, object? Estado)> _fila = [];

        public override void Post(SendOrPostCallback d, object? state) => _fila.Add((d, state));

        public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException();

        public static (bool Terminou, Exception? Erro, T? Resultado) Rodar<T>(Func<T> acao, TimeSpan limite)
        {
            var contexto = new ContextoDeUmaThread();
            Exception? erro = null;
            T? resultado = default;
            var thread = new Thread(() =>
            {
                SetSynchronizationContext(contexto);
                try
                {
                    resultado = acao();
                }
                catch (Exception e)
                {
                    erro = e;
                }
                finally
                {
                    contexto._fila.CompleteAdding();
                }

                foreach (var (d, s) in contexto._fila.GetConsumingEnumerable())
                {
                    d(s);
                }
            })
            { IsBackground = true };
            thread.Start();
            var terminou = thread.Join(limite);
            return (terminou, erro, resultado);
        }
    }
}
