using CDML.Robos.Apoio;
using Xunit.Abstractions;

namespace CDML.Robos.Carga;

/// <summary>
/// A carga em toda rodada (v98-2, item 2; pedido do Chefe, 30/11/2026): a mesma prova de carga da homologação, mas contra o
/// sistema DE VERDADE subido pelo próprio CI, sobre um banco fictício novo (semear-ficticio) e as 4 contas de teste
/// (criar-usuarios-de-teste, senhas só num arquivo temporário, apagado no fim). Sem homologação, sem a prévia, sem rede.
/// Reprova pela mesma meta (p95 por tela, zero queda, zero erro) e também por qualquer "fail:" no registro do servidor.
/// </summary>
public sealed class CargaNoCiTests(ITestOutputHelper saida)
{
    [FatoDaCargaNoCi]
    public async Task Sistema_verdadeiro_com_banco_ficticio_aguenta_a_carga()
    {
        var pasta = Directory.CreateDirectory(ConfiguracaoDaCarga.PastaDeSaida).FullName;
        await using var banco = await BancoDosRobos.CriarAsync(ConfiguracaoDosRobos.ConexaoDoPostgres!);
        // Os perfis de partida (Recepção, Profissional, Financeiro, Gerente) antes dos dados e das contas de teste.
        await ServidorDosRobos.RodarComandoAsync(banco.Conexao, "acesso", "preparar");
        await ServidorDosRobos.RodarComandoAsync(banco.Conexao, "semear-ficticio", "--confirmar", "FICTICIO");
        var contas = Path.Combine(Path.GetTempPath(), $"cdml-carga-ci-{Guid.NewGuid():N}.txt");
        try
        {
            await ServidorDosRobos.RodarComandoAsync(banco.Conexao, "criar-usuarios-de-teste", "--confirmar", "FICTICIO", "--saida", contas);
            await using var servidor = await ServidorDosRobos.SubirAsync(banco.Conexao, pasta, sistemaVerdadeiro: true);
            servidor.FalhasNovas();   // o que veio da subida não é da carga
            Environment.SetEnvironmentVariable("CDML_CARGA_ENDERECO", servidor.Endereco);
            Environment.SetEnvironmentVariable("CDML_CARGA_CONTAS", contas);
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

            var falhas = servidor.FalhasNovas();
            saida.WriteLine(falhas.Count == 0 ? "servidor: nenhum fail: na carga" : "servidor:\n" + string.Join('\n', falhas.Take(20)));
            Assert.True(daCarga is null && falhas.Count == 0,
                $"{daCarga?.Message}\n{(falhas.Count == 0 ? string.Empty : "Falhas no servidor durante a carga:\n" + string.Join('\n', falhas.Take(20)))}");
        }
        finally
        {
            if (File.Exists(contas)) File.Delete(contas);
        }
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
