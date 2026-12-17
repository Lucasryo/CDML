using CDML.Dominio.Acesso;

namespace CDML.Aplicacao.Consultorio;

/// <summary>
/// As permissões do consultório. LGPD: ler e escrever o prontuário pede a permissão E um usuário ligado a um profissional na
/// agenda (Recepção › Agenda › ligar usuário). Assim o Gerente, que recebe sozinho toda permissão de operação, não lê
/// evolução nem prescrição: ele não é profissional de saúde. A recepção vê só que houve atendimento.
/// </summary>
public static class PermissoesDoConsultorio
{
    /// <summary>Atender: chamar, abrir o atendimento, escrever a evolução, prescrever, atestar, pedir exame e finalizar.</summary>
    [Permissao("Consultório", "atender", PerfisDePartida = PerfilDePartida.Profissional,
        Descricao = "Chamar os próprios pacientes, escrever a evolução, prescrever, emitir atestado e declaração, pedir exame e finalizar o atendimento. Só vale para o usuário ligado a um profissional.")]
    public const string Atender = "Consultorio.Atender";

    /// <summary>
    /// v120 (dono, 15/12/2026): o "Atender" clicado no paciente errado volta atrás. Só o profissional do atendimento, e só com o
    /// atendimento sem nada lançado (documento, receita, mapa): o paciente volta à espera com a chegada; a trilha guarda quem e quando.
    /// </summary>
    [Permissao("Consultório", "devolver o atendimento à espera", PerfisDePartida = PerfilDePartida.Profissional,
        Descricao = "Devolver à espera o paciente cujo atendimento foi aberto por engano, enquanto nada foi lançado nele (documento, receita, mapa); o texto fica como rascunho. Só o profissional do atendimento; fica na trilha.")]
    public const string DevolverAtendimentoAEspera = "Consultorio.DevolverAtendimentoAEspera";

    /// <summary>Ler o prontuário (evolução, prescrição, atestados, pedidos de exame, anexos e o resumo clínico).</summary>
    [Permissao("Consultório", "ler o prontuário", PerfisDePartida = PerfilDePartida.Profissional,
        Descricao = "Ler a evolução, as prescrições, os atestados, os pedidos de exame, os anexos e o resumo clínico do paciente. Só vale para o usuário ligado a um profissional.")]
    public const string VerProntuario = "Consultorio.VerProntuario";

    /// <summary>
    /// Anexar arquivo à ficha do paciente (o exame que o paciente trouxe, por exemplo). Anexar não dá leitura. Nasce com o
    /// Profissional e, desde a v100 (dono, 01/12/2026: "a recepção anexa e o médico vê"), com a Recepção, que anexa ao agendar e na
    /// Recepção do dia sem abrir (abrir é do prontuário ou de "ver e imprimir evoluções").
    /// </summary>
    [Permissao("Ficha do paciente", "anexar arquivo", PerfisDePartida = PerfilDePartida.Profissional | PerfilDePartida.Recepcao,
        Descricao = "Enviar um arquivo para a ficha do paciente (resultado de exame, laudo, documento). Quem só anexa não abre os arquivos: abrir é do prontuário.")]
    public const string Anexar = "Consultorio.Anexar";

    /// <summary>
    /// Ver e imprimir as evoluções do paciente sem ser profissional (decisão do dono, 22/11/2026, ciente do sigilo): a recepção
    /// abre a aba Evoluções da ficha e imprime em A4. Só ler e imprimir: nada clínico se edita, ninguém assina como médico. Toda
    /// abertura e impressão vai para "Quem leu o prontuário" (quem, quando, o quê). Nasce na Recepção; o Gerente recebe sozinho
    /// (toda permissão de operação) e o Master também. A clínica tira no perfil quando quiser.
    /// </summary>
    [Permissao("Ficha do paciente", "ver e imprimir evoluções", PerfisDePartida = PerfilDePartida.Recepcao,
        Descricao = "Abrir a aba Evoluções da ficha e imprimir as evoluções em A4, sem editar nada. Cada abertura e impressão fica em Quem leu o prontuário.")]
    public const string VerEImprimirEvolucoes = "Consultorio.VerEImprimirEvolucoes";

    /// <summary>
    /// v118 (pedido da clínica): o médico da ultrassonografia faz o laudo e, no outro dia, a recepção imprime o laudo salvo para o
    /// paciente. No mesmo molde de <see cref="VerEImprimirEvolucoes"/>: a aba "Documentos emitidos" de Consultório › Documentos
    /// lista todos os documentos emitidos e a recepção abre a folha A4 (com a assinatura e o carimbo do médico) e imprime. Só ler e
    /// imprimir: não emite, não edita, não cancela; a receita de controle especial e o documento cancelado não se imprimem por aqui
    /// (2ª via de controlada é do médico). Toda abertura e impressão vai para "Quem leu o prontuário". Nasce na Recepção; o perfil
    /// Recepção que já existe recebe na partida do sistema (PreparacaoDoAcesso incorpora a permissão nova aos perfis de partida, sem migração).
    /// </summary>
    [Permissao("Consultório", "ver e imprimir documentos emitidos", PerfisDePartida = PerfilDePartida.Recepcao,
        Descricao = "Abrir a aba Documentos emitidos (Consultório › Documentos) e imprimir em A4, com a assinatura, o laudo, a receita, o atestado e os outros documentos já emitidos, sem emitir, editar nem cancelar. Cada abertura e impressão fica em Quem leu o prontuário.")]
    public const string VerEImprimirDocumentos = "Consultorio.VerEImprimirDocumentos";

    /// <summary>LGPD: ler o registro de quem leu o prontuário (quem, quando, o quê). Da gestão; não dá leitura do prontuário.</summary>
    [Permissao("Consultório", "ver quem leu o prontuário", PerfisDePartida = PerfilDePartida.Gerente,
        Descricao = "Ver o registro de quem abriu o prontuário dos pacientes (atendimento, histórico, documento, anexo), com usuário e hora. Não mostra o conteúdo clínico.")]
    public const string VerLeiturasDoProntuario = "Consultorio.VerLeiturasDoProntuario";

    /// <summary>
    /// Ver o consultório de todos os profissionais (decisão do dono, 19/11/2026: "o Master vê tudo, mesmo sem ser profissional"):
    /// Meu dia, Minha agenda, Documentos e Procedimentos de qualquer profissional, com o seletor "Profissional". Ver não
    /// é atender: atender, escrever, prescrever e emitir continuam só do profissional ligado. Toda leitura de prontuário vai
    /// para o registro de leituras (LGPD). É configuração sensível: nasce só com o Master, que pode dar a outra pessoa.
    /// </summary>
    [Permissao("Consultório", "ver o de todos os profissionais",
        Descricao = "Ver o Meu dia, a agenda, os documentos e os procedimentos de todos os profissionais, escolhendo quem ver. Não atende nem assina por ninguém; cada leitura de prontuário fica registrada.")]
    public const string VerTodos = "Consultorio.VerTodos";

    /// <summary>
    /// Emitir documento (laudo, atestado, declaração, pedido de exame, receita, encaminhamento, termo) EM NOME de um profissional
    /// (documentos profissionais, dono 26/11/2026): quem emite prepara; quem assina continua o profissional, com o carimbo e a linha
    /// de assinatura dele; ele recebe o aviso e pode cancelar com motivo. Configuração sensível: nasce só com o Master (o Gerente
    /// NÃO recebe), que pode dar a uma pessoa. Não vale dentro do atendimento (evolução e prescrição seguem só do profissional),
    /// nem para a receita de controle especial, nem para assinatura com certificado digital.
    /// </summary>
    [Permissao("Consultório", "emitir documento em nome do profissional",
        Descricao = "Preparar e imprimir laudo, atestado e afins em nome de um profissional de saúde, que assina, recebe o aviso e pode cancelar. A trilha guarda quem emitiu.")]
    public const string EmitirEmNome = "Consultorio.EmitirEmNome";

    /// <summary>
    /// Mover para outro paciente ou remover (com motivo) um exame de imagem DICOM guardado por OUTRA pessoa (v118, A8 do "errei, e
    /// agora?"). Quem guardou corrige o próprio exame só com a permissão de anexar; o de outra pessoa é do Master de partida
    /// (configuração sensível: o Gerente não recebe), que pode dar a alguém. Tudo vai para a trilha, com o motivo.
    /// </summary>
    [Permissao("Consultório", "mover ou remover exame de imagem de outra pessoa",
        Descricao = "Mover para o paciente certo ou remover, com motivo, um exame de imagem (DICOM) que outra pessoa guardou. Quem guardou já corrige o próprio. Fica na trilha.")]
    public const string CorrigirExamesDeImagem = "Consultorio.CorrigirExamesDeImagem";

    /// <summary>
    /// Criar e editar os modelos de documento DA CLÍNICA (v105, dono, 02/12/2026): atestado, receita, pedido de exame, laudo,
    /// encaminhamento e termo que valem para todos os profissionais, depois dos modelos de cada um. É texto de documento, não
    /// prontuário: não lê paciente nem assina. Operação: o Gerente recebe sozinho; o Master tem tudo.
    /// </summary>
    [Permissao("Consultório", "modelos de documento da clínica",
        Descricao = "Criar, editar e arquivar os modelos de documento que valem para todos os profissionais (atestado, receita, pedido de exame, laudo, encaminhamento e termo). Não abre prontuário nem assina.")]
    public const string ModelosDaClinica = "Consultorio.ModelosDaClinica";
}
