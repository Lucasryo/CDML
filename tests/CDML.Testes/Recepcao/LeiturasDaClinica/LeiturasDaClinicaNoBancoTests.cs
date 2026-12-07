using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Infraestrutura.Persistencia;
using CDML.Infraestrutura.Persistencia.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Telas.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v117 (Chefe, teto da Recepção do dia): o horário da clínica é lido UMA vez por circuito (LeiturasDaClinica), e quem grava o
/// horário, em qualquer circuito, faz o retrato guardado vencer na hora. Cada operação abre um escopo (um banco) novo; o retrato
/// é do circuito. Aqui, dois "circuitos" e operações em escopos próprios, sobre o banco de verdade.
/// Roda sozinho (SemParalelo): a versão é do processo, e outro teste gravando em paralelo vence o retrato no meio (CI da v117, 07/12).
/// </summary>
[Collection(SemParalelo.Nome)]
public class LeiturasDaClinicaNoBancoTests
{
    [FatoComBanco]
    public async Task O_circuito_le_o_horario_uma_vez_e_a_gravacao_de_outra_pessoa_faz_ler_de_novo()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        var circuito = new LeiturasDaClinica();
        var outro = new LeiturasDaClinica();

        // 1ª operação do circuito: lê o banco (sem horário gravado, o padrão; o retrato guarda o que leu).
        var antes = await NaOperacaoAsync(a, circuito, d => LeiturasDaClinica.PreferenciasAsync(d));
        antes.Comandos.Should().Be(1);

        // 2ª operação, escopo e banco novos: vem do retrato do circuito, sem ir ao banco.
        var deNovo = await NaOperacaoAsync(a, circuito, d => LeiturasDaClinica.PreferenciasAsync(d));
        deNovo.Comandos.Should().Be(0, "o horário já foi lido neste circuito");

        // Outra pessoa (outro circuito) grava o horário: a clínica passa a abrir às 08:00.
        await NaOperacaoAsync(a, outro, async d =>
        {
            var p = PreferenciasDaRecepcao.Padrao();
            p.DefinirHorario([DayOfWeek.Monday, DayOfWeek.Tuesday], new TimeOnly(8, 0), new TimeOnly(17, 0), 30, new Autor(null, "Gerente Exemplo"), a.Relogio.Agora);
            d.Adicionar(p);
            await d.SalvarAsync();
            return p;
        });

        var depois = await NaOperacaoAsync(a, circuito, d => LeiturasDaClinica.PreferenciasAsync(d));
        depois.Comandos.Should().Be(1, "a gravação do horário vence o retrato de todo circuito");
        depois.Valor.AbreAs.Should().Be(new TimeOnly(8, 0));
        depois.Valor.Abre(DayOfWeek.Wednesday).Should().BeFalse();
    }

    /// <summary>Uma operação: escopo novo, banco novo, com os retratos do circuito; devolve o valor e quantos comandos foram ao banco.</summary>
    private static async Task<(PreferenciasDaRecepcao Valor, int Comandos)> NaOperacaoAsync(AmbienteComBanco a, LeiturasDaClinica circuito,
        Func<IDadosDoFinanceiro, Task<PreferenciasDaRecepcao>> fazer)
    {
        await using var escopo = a.Escopos.CreateAsyncScope();
        var leituras = new LeiturasDaClinica();
        leituras.UsarOsDoCircuito(circuito);
        var banco = escopo.ServiceProvider.GetRequiredService<BancoCdml>();
        var dados = new DadosDoFinanceiroEf(banco, leituras);
        var contador = new ContarConsultas();
        banco.Database.GetDbConnection().StateChange += contador.Aberta;
        var valor = await fazer(dados);
        return (valor, contador.Aberturas);
    }

    /// <summary>Conta as aberturas da conexão: cada leitura pelo EF abre e fecha a conexão uma vez.</summary>
    private sealed class ContarConsultas
    {
        public int Aberturas { get; private set; }

        public void Aberta(object? sender, System.Data.StateChangeEventArgs e)
        {
            if (e.CurrentState == System.Data.ConnectionState.Open) Aberturas++;
        }
    }
}
