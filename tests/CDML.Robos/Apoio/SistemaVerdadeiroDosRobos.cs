namespace CDML.Robos.Apoio;

/// <summary>
/// O sistema DE VERDADE para os robôs (v98-2, itens 2 e 12): um banco novo, os perfis de partida (acesso preparar), os dados
/// fictícios (semear-ficticio), as 4 contas de teste (criar-usuarios-de-teste, senhas só num arquivo temporário 0600) e o CDML
/// sem a prévia. Tudo some no fim: o banco é apagado e o arquivo das senhas também.
/// </summary>
public sealed class SistemaVerdadeiroDosRobos : IAsyncDisposable
{
    private SistemaVerdadeiroDosRobos(BancoDosRobos banco, ServidorDosRobos servidor, string contas)
    {
        Banco = banco;
        Servidor = servidor;
        ArquivoDasContas = contas;
    }

    public BancoDosRobos Banco { get; }

    public ServidorDosRobos Servidor { get; }

    /// <summary>As contas de teste, email&lt;TAB&gt;senha (provisória até o primeiro acesso, que a troca e grava aqui).</summary>
    public string ArquivoDasContas { get; }

    public static async Task<SistemaVerdadeiroDosRobos> SubirAsync(string pastaDeSaida)
    {
        var banco = await BancoDosRobos.CriarAsync(ConfiguracaoDosRobos.ConexaoDoPostgres
            ?? throw new InvalidOperationException("Defina CDML_TESTES_POSTGRES."));
        var contas = Path.Combine(Path.GetTempPath(), $"cdml-contas-{Guid.NewGuid():N}.txt");
        try
        {
            // Os perfis de partida antes dos dados e das contas de teste.
            await ServidorDosRobos.RodarComandoAsync(banco.Conexao, "acesso", "preparar");
            await ServidorDosRobos.RodarComandoAsync(banco.Conexao, "semear-ficticio", "--confirmar", "FICTICIO");
            await ServidorDosRobos.RodarComandoAsync(banco.Conexao, "criar-usuarios-de-teste", "--confirmar", "FICTICIO", "--saida", contas);
            var servidor = await ServidorDosRobos.SubirAsync(banco.Conexao, Directory.CreateDirectory(pastaDeSaida).FullName, sistemaVerdadeiro: true);
            servidor.FalhasNovas();   // o que veio da subida não é do robô
            return new SistemaVerdadeiroDosRobos(banco, servidor, contas);
        }
        catch
        {
            if (File.Exists(contas)) File.Delete(contas);
            await banco.DisposeAsync();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        // As senhas saem PRIMEIRO: se o servidor ou o banco lançarem ao fechar, o arquivo já não está no /tmp (revisão da Clínica).
        if (File.Exists(ArquivoDasContas)) File.Delete(ArquivoDasContas);
        try
        {
            await Servidor.DisposeAsync();
        }
        finally
        {
            await Banco.DisposeAsync();
        }
    }
}
