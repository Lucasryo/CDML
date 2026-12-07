using CDML.Aplicacao.Analise.Resumo;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Testes.Acesso.Apoio;
using CDML.Testes.Telas.Apoio;
using CDML.Web.Implantacao;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Testes.Telas;

/// <summary>
/// v117 (lição 95): o sino ("Precisa de você") pergunta antes, numa leitura, se a competência PODE ter repasse a fechar, e só então
/// calcula profissional por profissional. Aqui, sobre a semente fictícia num dia fixo (07/12/2026, novembro cheio), o atalho dá os
/// MESMOS números do cálculo por profissional, em 2 meses (novembro e dezembro) e com 4 profissionais: sem regra, nada a fechar nos
/// dois caminhos; com regra para os 4, a linha do sino é a do resumo completo.
/// </summary>
[Collection(SemParalelo.Nome)]
public sealed class RepassesNoSinoNoBancoTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 7, 13, 0, 0, TimeSpan.FromHours(-3));

    [FatoComPostgres]
    public async Task O_atalho_do_sino_da_os_mesmos_numeros_do_calculo_por_profissional_em_2_meses_e_4_profissionais()
    {
        using var t = await TelasSobreOBanco.CriarAsync(s => s.Replace(ServiceDescriptor.Singleton<CDML.Aplicacao.Portas.IRelogio>(new RelogioDoSemeador(Agora))));
        (await ComandosDoSemeador.SemearAsync(t.ConfiguracaoDoSemeador(), ["--confirmar", SemeadorFicticio.PalavraDeConfirmacao], TextWriter.Null, TextWriter.Null, Agora))
            .Should().Be(0);
        List<Guid> profissionais;
        await using (var banco = t.Banco.NovoContexto())
        {
            profissionais = await banco.Set<ProfissionalDaClinica>().AsNoTracking().Where(p => p.Ativo).OrderBy(p => p.Nome).Select(p => p.Id).Take(4).ToListAsync();
        }

        profissionais.Should().HaveCount(4, "a semente tem 4 profissionais");
        var repasses = t.Services.GetRequiredService<IServicoDeRepasses>();
        var gestao = t.Services.GetRequiredService<IPendenciasDaGestao>();
        var meses = new[] { (Ano: 2026, Mes: 11), (Ano: 2026, Mes: 12) };

        // Sem regra: o atalho diz "não pode ter" e o cálculo de cada profissional concorda (nada a fechar).
        foreach (var (ano, mes) in meses)
        {
            (await repasses.PodeTerAFecharAsync(ano, mes)).Should().BeFalse($"{mes}/{ano}: sem regra nem ajuste positivo");
            var completo = await repasses.ResumirAsync(ano, mes);
            (completo.AFechar, completo.ProfissionaisAFechar).Should().Be((0m, 0), $"{mes}/{ano}: o cálculo por profissional também não dá valor");
        }

        (await gestao.ListarAsync()).Should().NotContain(p => p.Tipo == TiposDePendencia.RepassesAFechar);

        // Com regra para os 4: o atalho deixa calcular, e a linha do sino é a do resumo completo de novembro.
        foreach (var id in profissionais)
        {
            (await repasses.IncluirRegraAsync(new NovaRegraDeRepasse(id, null, null, TipoDeRepasse.Percentual, 50m, BaseDoRepasse.Recebido, new DateOnly(2026, 10, 1))))
                .Sucesso.Should().BeTrue();
        }

        foreach (var (ano, mes) in meses)
        {
            (await repasses.PodeTerAFecharAsync(ano, mes)).Should().BeTrue($"{mes}/{ano}: há regra");
        }

        var novembro = await repasses.ResumirAsync(2026, 11);
        novembro.AFechar.Should().BeGreaterThan(0m, "novembro tem recebidos na semente e a regra paga 50%");
        var linha = (await gestao.ListarAsync()).Should().ContainSingle(p => p.Tipo == TiposDePendencia.RepassesAFechar).Subject;
        (linha.Valor, linha.Quantidade).Should().Be((novembro.AFechar, novembro.ProfissionaisAFechar), "o sino mostra o mesmo número do cálculo por profissional");
    }
}
