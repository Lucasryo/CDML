namespace CDML.Dominio.Cobranca;

/// <summary>
/// A régua com que a clínica começa: seis etapas (−3, 0, +5, +12, +20, +30), textos secos e
/// respeitosos, nenhuma ameaça. Espaçadas para caber no limite de 2 mensagens em 7 dias. Nasce
/// desligada; o gestor revê os textos e liga. Os identificadores são fixos para a mesma régua padrão
/// ser reconhecida em qualquer instalação.
/// </summary>
public static class ReguaPadrao
{
    public static readonly Guid Id = new("6c0b7a3e-0000-4000-8000-000000000001");

    private const string Rodape = "Se o pagamento já foi feito, por favor desconsidere esta mensagem. Se preferir não receber estes lembretes, responda a este e-mail ou fale com a clínica pelo {telefone_clinica}.\n\n{clinica}";

    private const string RodapeCurto = "Se já pagou, desconsidere. Para não receber estes lembretes, responda PARAR.";

    public static Regua Criar()
    {
        var regua = new Regua(Id, "Régua de cobrança");

        regua.AdicionarEtapa(new Guid("6c0b7a3e-0000-4000-8000-000000000011"), "Lembrete", -3, CanalDeCobranca.Email, new ModeloDeMensagem(
            "Lembrete de pagamento — {clinica}",
            "Olá, {primeiro_nome}.\n\nPassando para lembrar que o pagamento de {valor} vence em {vencimento}.\n\nSe quiser pagar por PIX, use o código copia e cola abaixo:\n{pix_copia_e_cola}\n\n" + Rodape,
            "Olá, {primeiro_nome}. Aqui é da {clinica}. Lembrando que o pagamento de {valor} vence em {vencimento}. PIX copia e cola: {pix_copia_e_cola} " + RodapeCurto));

        regua.AdicionarEtapa(new Guid("6c0b7a3e-0000-4000-8000-000000000012"), "No dia", 0, CanalDeCobranca.Email, new ModeloDeMensagem(
            "Pagamento com vencimento hoje — {clinica}",
            "Olá, {primeiro_nome}.\n\nHoje é o dia do vencimento do pagamento de {valor}.\n\nPIX copia e cola:\n{pix_copia_e_cola}\n\n" + Rodape,
            "Olá, {primeiro_nome}. Aqui é da {clinica}. Hoje vence o pagamento de {valor}. PIX copia e cola: {pix_copia_e_cola} " + RodapeCurto));

        regua.AdicionarEtapa(new Guid("6c0b7a3e-0000-4000-8000-000000000013"), "Primeiro aviso", 5, CanalDeCobranca.TarefaWhatsApp, new ModeloDeMensagem(
            "Pagamento em aberto — {clinica}",
            "Olá, {primeiro_nome}.\n\nNão identificamos o pagamento de {valor}, com vencimento em {vencimento}. Pode ter sido só um esquecimento.\n\nPIX copia e cola:\n{pix_copia_e_cola}\n\n" + Rodape,
            "Olá, {primeiro_nome}. Aqui é da {clinica}. Não identificamos o pagamento de {valor}, que venceu em {vencimento}. Se ajudar, o PIX copia e cola é: {pix_copia_e_cola} " + RodapeCurto));

        regua.AdicionarEtapa(new Guid("6c0b7a3e-0000-4000-8000-000000000014"), "Segundo aviso", 12, CanalDeCobranca.Email, new ModeloDeMensagem(
            "Pagamento em aberto — {clinica}",
            "Olá, {primeiro_nome}.\n\nConsta em aberto o valor de {valor}:\n{parcelas}\n\nSe precisar combinar uma data ou outra forma de pagamento, fale com a gente pelo {telefone_clinica}.\n\nPIX copia e cola:\n{pix_copia_e_cola}\n\n" + Rodape,
            "Olá, {primeiro_nome}. Aqui é da {clinica}. Consta em aberto o valor de {valor}, vencido há {dias_em_atraso} dias. Se precisar combinar uma data, é só responder. " + RodapeCurto));

        regua.AdicionarEtapa(new Guid("6c0b7a3e-0000-4000-8000-000000000015"), "Contato da equipe", 20, CanalDeCobranca.TarefaWhatsApp, new ModeloDeMensagem(
            "Pagamento em aberto — {clinica}",
            "Olá, {primeiro_nome}.\n\nSeguimos com o valor de {valor} em aberto desde {vencimento}. Podemos combinar uma data ou um parcelamento: fale com a gente pelo {telefone_clinica}.\n\n" + Rodape,
            "Olá, {primeiro_nome}. Aqui é da {clinica}. Seguimos com {valor} em aberto desde {vencimento}. Podemos combinar uma data ou um parcelamento? " + RodapeCurto));

        regua.AdicionarEtapa(new Guid("6c0b7a3e-0000-4000-8000-000000000016"), "Ligar para o paciente", 30, CanalDeCobranca.AvisoInterno, new ModeloDeMensagem(
            "Ligar para {primeiro_nome}",
            "{primeiro_nome} está com {valor} em aberto há {dias_em_atraso} dias. Ligue, ouça e, se for o caso, registre uma promessa de pagamento ou proponha um acordo no financeiro.",
            "Ligar para {primeiro_nome}: {valor} em aberto há {dias_em_atraso} dias."));

        return regua;
    }
}
