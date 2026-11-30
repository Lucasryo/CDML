namespace CDML.Aplicacao.Implantacao;

/// <summary>
/// A pausa das tarefas em segundo plano durante o escoamento da troca de cor (v98, item 3).
/// Na troca azul/verde, a cor velha continua viva até os circuitos abertos saírem (no máximo 10 min). Nesse tempo ela
/// não pode mandar WhatsApp, rodar a régua de cobrança, aceitar pedidos do portal nem fechar caixa em dobro com a cor
/// nova. O script da troca cria o arquivo de pausa na pasta de execução da cor velha (/run/cdml-&lt;cor&gt;/escoando,
/// que o systemd apaga quando a cor para); a variável Tarefas__ArquivoDePausa, na unidade cdml@.service, diz onde ele
/// fica. Sem a variável (homologação, máquina de quem desenvolve), nunca pausa.
/// </summary>
public static class PausaDasTarefas
{
    /// <summary>A variável de ambiente com o caminho do arquivo de pausa.</summary>
    public const string Variavel = "Tarefas__ArquivoDePausa";

    /// <summary>Verdadeiro quando esta cor está escoando: a rodada da tarefa deve ser pulada.</summary>
    public static bool Pausadas => EstaPausada(Environment.GetEnvironmentVariable(Variavel));

    /// <summary>A regra, separada para o teste: pausa só com caminho configurado e arquivo presente.</summary>
    public static bool EstaPausada(string? arquivo) => !string.IsNullOrWhiteSpace(arquivo) && File.Exists(arquivo);
}
