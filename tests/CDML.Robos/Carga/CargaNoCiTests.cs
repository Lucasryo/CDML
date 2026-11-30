using CDML.Robos.Apoio;
using Xunit.Abstractions;

namespace CDML.Robos.Carga;

/// <summary>
/// A carga em toda rodada (v98-2, item 2; pedido do Chefe, 30/11/2026): a mesma prova de carga da homologação, mas contra o
/// sistema DE VERDADE subido pelo próprio CI (<see cref="SistemaVerdadeiroDosRobos"/>), sobre um banco fictício novo. Sem
/// homologação, sem a prévia, sem rede. Reprova pela mesma meta (p95 por tela, zero queda, zero erro) e também por qualquer
/// "fail:" no registro do servidor.
/// </summary>
public sealed class CargaNoCiTests(ITestOutputHelper saida)
{
    [FatoDaCargaNoCi]
    public async Task Sistema_verdadeiro_com_banco_ficticio_aguenta_a_carga()
    {
        await using var sistema = await SistemaVerdadeiroDosRobos.SubirAsync(ConfiguracaoDaCarga.PastaDeSaida);
        Environment.SetEnvironmentVariable("CDML_CARGA_ENDERECO", sistema.Servidor.Endereco);
        Environment.SetEnvironmentVariable("CDML_CARGA_CONTAS", sistema.ArquivoDasContas);
        Environment.SetEnvironmentVariable("CDML_CARGA_TROCAR_SENHA", "1");

        Exception? daCarga = null;
        try
        {
            await new CargaDaHomologacaoTests(saida).Usuarios_ao_mesmo_tempo_ficam_dentro_da_meta();
        }
        catch (Exception e) when (e is Xunit.Sdk.XunitException)
        {
            daCarga = e;
        }

        var falhas = sistema.Servidor.FalhasNovas();
        saida.WriteLine(falhas.Count == 0 ? "servidor: nenhum fail: na carga" : "servidor:\n" + string.Join('\n', falhas.Take(20)));
        Assert.True(daCarga is null && falhas.Count == 0,
            $"{daCarga?.Message}\n{(falhas.Count == 0 ? string.Empty : "Falhas no servidor durante a carga:\n" + string.Join('\n', falhas.Take(20)))}");
    }
}

/// <summary>Só com CDML_ROBOS=carga-ci e o PostgreSQL do CI (CDML_TESTES_POSTGRES).</summary>
public sealed class FatoDaCargaNoCiAttribute : FactAttribute
{
    public FatoDaCargaNoCiAttribute()
    {
        Skip = !ConfiguracaoDosRobos.CargaNoCiLigada ? "Carga do CI desligada: defina CDML_ROBOS=carga-ci."
            : ConfiguracaoDosRobos.ConexaoDoPostgres is null ? "Carga do CI sem banco: defina CDML_TESTES_POSTGRES."
            : null;
    }
}
