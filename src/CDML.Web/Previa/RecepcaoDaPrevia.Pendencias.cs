using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using Contraparte = CDML.Dominio.Cadastros.Contraparte;

namespace CDML.Web.Previa;

/// <summary>
/// Recados, retornos devidos e documentos na prévia, em todos os estados: recado urgente e atrasado, para a Dra. Lívia (a pessoa
/// da prévia), de saúde para outro profissional (a recepção vê o assunto reservado), para o faturamento e o financeiro,
/// respondido aguardando o retorno, resolvido; retornos no prazo, vencendo, vencido, marcado e pedido pelo profissional e
/// encaminhamento; documentos pedidos ao profissional, aguardando o laboratório, parados, avisados, retirados por terceiro e
/// enviados. Tudo fictício. Os serviços são os do motor.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    public IPendenciasNaTela Pendencias(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new PendenciasSobreOMotor(new ServicoDasPendencias(dados, usuario, relogio, _calendario));
    }

    private static void SemearPendencias(DadosEmMemoria d, DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        Guid Pessoa(string nome) => d.Ler<Contraparte>().First(c => c.Nome == nome && c.Tipo == TipoDeContraparte.Paciente).Id;
        var profissionais = d.Ler<ProfissionalDaClinica>().ToDictionary(p => p.Nome);
        var livia = profissionais["Dra. Lívia Moraes"];
        var caio = profissionais["Dr. Caio Bittencourt"];
        var teresa = profissionais["Dra. Teresa Aguiar"];
        var tipos = d.Ler<TipoDeAtendimentoDaAgenda>().ToDictionary(t => t.Nome);
        var convenios = d.Ler<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Convenio).ToDictionary(c => c.Nome, c => d.Ler<ConvenioDeFaturamento>().First(v => v.ContraparteId == c.Id).Id);
        DateTimeOffset Em(DateOnly dia, int h, int m) => new(dia.ToDateTime(new TimeOnly(h, m)), Fuso);
        var joana = autor;
        var caioUsuario = new Autor(null, "Dr. Caio Bittencourt");

        // O cadastro do prazo de retorno: a consulta dá retorno em 30 dias; pela Convênio Fictício E, 20; a Convênio Fictício G não dá retorno.
        d.Por(PrazoDeRetorno.Definir(tipos["Consulta"].Id, null, 30, joana, agora.AddDays(-60)));
        d.Por(PrazoDeRetorno.Definir(tipos["Consulta"].Id, convenios["Convênio Fictício E"], 20, joana, agora.AddDays(-60)));
        d.Por(PrazoDeRetorno.Definir(tipos["Consulta"].Id, convenios["Convênio Fictício G"], 0, joana, agora.AddDays(-60)));
        d.Por(PrazoDeRetorno.Definir(tipos["Sessão de psicologia"].Id, null, 15, joana, agora.AddDays(-60)));

        // Recados.
        Recado Recado(DadosDoRecado dados, DateTimeOffset anotadoEm) => d.Por(CDML.Dominio.Recepcao.Recado.Anotar(dados, joana, anotadoEm));
        Recado(new DadosDoRecado(Pessoa("Marta Coelho Dias"), null, null, "Quer o relatório para a perícia do INSS", "Pediu para a Dra. ligar entre 14h e 16h.",
            false, DestinoDoRecado.Profissional, livia.Id, UrgenciaDoRecado.Normal, Em(hoje, 18, 0)), Em(hoje, 8, 12));
        Recado(new DadosDoRecado(Pessoa("José Roberto Alves"), "Sônia (esposa)", "(00) 97777-1201", "Dúvida sobre o remédio novo",
            "A esposa pergunta se ele pode tomar o remédio novo junto com o da pressão. Está com tontura desde ontem.", true, DestinoDoRecado.Profissional, livia.Id,
            UrgenciaDoRecado.Urgente, agora.AddMinutes(-20)), agora.AddHours(-3));
        Recado(new DadosDoRecado(Pessoa("Irene Castro Lobo"), null, null, "Resultado do ultrassom", "Quer saber se o resultado veio alterado.", true,
            DestinoDoRecado.Profissional, caio.Id, UrgenciaDoRecado.Normal, Em(hoje.AddDays(1), 18, 0)), Em(hoje, 7, 45));
        Recado(new DadosDoRecado(null, "Laboratório Fictício Análises", "(00) 3333-0001", "Confirmar recebimento dos tubos de coleta", null, false, DestinoDoRecado.Recepcao,
            null, UrgenciaDoRecado.Normal, Em(hoje, 17, 0)), Em(hoje, 7, 50));
        Recado(new DadosDoRecado(Pessoa("Tiago Leal Pires"), null, null, "Guia do exame negada pelo convênio", "A Convênio Fictício G disse que falta a senha. Quer saber o que fazer.",
            false, DestinoDoRecado.Faturamento, null, UrgenciaDoRecado.Normal, Em(hoje.AddDays(1), 18, 0)), Em(hoje, 7, 55));
        Recado(new DadosDoRecado(null, "Fornecedor Exemplo de Materiais", "(00) 3333-0002", "Boleto de outubro em aberto", "Pede retorno do financeiro sobre o pagamento.",
            false, DestinoDoRecado.Financeiro, null, UrgenciaDoRecado.Normal, Em(hoje.AddDays(-1), 18, 0)), Em(hoje.AddDays(-2), 15, 10));
        var r6 = Recado(new DadosDoRecado(Pessoa("Helena Prado Nunes"), null, null, "Quer remarcar para a semana que vem", null, false, DestinoDoRecado.Gerencia, null,
            UrgenciaDoRecado.Normal, Em(hoje, 18, 0)), Em(hoje.AddDays(-1), 16, 30));
        d.Por(r6.Responder("Pode encaixar na terça às 8h, antes do horário normal.", new Autor(null, "Gerência"), Em(hoje, 7, 10)));
        var r7 = Recado(new DadosDoRecado(Pessoa("Dalva Pimentel Rocha"), null, null, "Pediu a 2ª via da receita", null, false, DestinoDoRecado.Profissional, teresa.Id,
            UrgenciaDoRecado.Normal, Em(hoje.AddDays(-1), 18, 0)), Em(hoje.AddDays(-2), 10, 0));
        d.Por(r7.Responder("Deixei a receita na recepção.", new Autor(null, "Dra. Teresa Aguiar"), Em(hoje.AddDays(-1), 17, 0)));
        d.Por(r7.RegistrarRetorno(MeioDeContato.Telefone, true, "Vem buscar amanhã de manhã.", joana, Em(hoje.AddDays(-1), 17, 20)));

        // Pacientes só desta parte (fora da agenda cheia da prévia, para o retorno não aparecer "marcado" por acaso).
        var n = 70;
        Guid Novo(string nome, int ano)
        {
            n++;
            var c = Contraparte.Criar(TipoDeContraparte.Paciente, nome, Cpf($"6{n:D2}829{n:D2}1"[..9]), agora);
            c.DefinirContato(null, $"(00) 9{n:D4}-{3000 + n:D4}", null);
            d.Por(c);
            d.Por(CDML.Dominio.Recepcao.Paciente.Criar(c, new FichaInformada(null, new DateOnly(ano, 1 + (n % 12), 1 + (n % 27)), SexoDoPaciente.NaoInformado,
                null, null, null, null, null, null), hoje, joana, agora));
            return c.Id;
        }

        var icaro = Novo("Ícaro Mendes Prado", 1974);
        var lorena = Novo("Lorena Bastos Quirino", 1989);
        var matias = Novo("Matias Oliveira Sá", 1962);
        var noemi = Novo("Noemi Freitas Lago", 1999);
        var pietra = Novo("Pietra Cardoso Vilela", 1985);
        var ulisses = Novo("Ulisses Ramos Teixeira", 1957);

        // Atendimentos que já aconteceram e geraram o direito a retorno (os dias de trás são fictícios).
        Agendamento Atendido(Guid paciente, ProfissionalDaClinica p, DateOnly dia, TimeOnly hora, TipoDeAtendimentoDaAgenda tipo, Guid? convenio)
        {
            var a = d.Por(Agendamento.Marcar(paciente, p.Id, dia, hora, tipo.DuracaoEmMinutos, tipo.Natureza, convenio, false, null, null, joana, Em(dia.AddDays(-7), 9, 0), tipo.Id));
            a.RegistrarChegada(dia, joana, Em(dia, hora.Hour, 0).AddMinutes(-10));
            a.MarcarAtendido(joana, Em(dia, hora.Hour, 0).AddMinutes(30));
            return a;
        }

        void Direito(Agendamento a, int dias) => d.Por(RetornoDevido.DoDireito(a, dias, joana, Em(a.Data, 12, 0))!);
        var consulta = tipos["Consulta"];
        Direito(Atendido(icaro, livia, hoje.AddDays(-16), new TimeOnly(9, 0), consulta, convenios["Convênio Fictício E"]), 20);
        Direito(Atendido(lorena, teresa, hoje.AddDays(-34), new TimeOnly(14, 0), consulta, null), 30);
        Direito(Atendido(matias, livia, hoje.AddDays(-5), new TimeOnly(10, 0), consulta, null), 30);
        Direito(Atendido(Pessoa("Bianca Furtado Reis"), livia, hoje.AddDays(-9), new TimeOnly(11, 0), consulta, null), 30);
        var comContato = d.Por(RetornoDevido.DoDireito(Atendido(noemi, teresa, hoje.AddDays(-25), new TimeOnly(15, 0), consulta, null), 30, joana,
            Em(hoje.AddDays(-25), 15, 30))!);
        comContato.RegistrarContato("Não atendeu; deixei recado na caixa postal.", Em(hoje.AddDays(-2), 10, 0));

        // Pedidos do profissional e encaminhamentos.
        d.Por(RetornoDevido.Pedir(pietra, livia.Id, null, null, 30, "Trazer o holter e os exames de sangue.", null, hoje.AddDays(-2),
            new Autor(UsuarioDaPrevia.IdFixo, "Dra. Lívia Moraes"), Em(hoje.AddDays(-2), 9, 10)));
        d.Por(RetornoDevido.Pedir(ulisses, livia.Id, null, "Fonoaudiologia", 10, "Dez sessões de fonoaudiologia.", null, hoje.AddDays(-1),
            new Autor(UsuarioDaPrevia.IdFixo, "Dra. Lívia Moraes"), Em(hoje.AddDays(-1), 9, 40)));
        d.Por(RetornoDevido.Pedir(Pessoa("Tiago Leal Pires"), caio.Id, teresa.Id, null, 7, null, null, hoje.AddDays(-3), caioUsuario, Em(hoje.AddDays(-3), 8, 50)));

        // Documentos para entregar, em todos os estados.
        DocumentoParaEntregar Documento(string paciente, TipoDoDocumentoParaEntregar tipo, string descricao, InicioDoDocumento inicio, ProfissionalDaClinica? p, DateOnly? prometido,
            DateTimeOffset em) =>
            d.Por(DocumentoParaEntregar.Protocolar(new DadosDoDocumento(Pessoa(paciente), tipo, descricao, inicio, p?.Id, prometido, null), joana, em));
        Documento("Marta Coelho Dias", TipoDoDocumentoParaEntregar.Relatorio, "Relatório para a perícia", InicioDoDocumento.PedirAoProfissional, livia, hoje.AddDays(3), Em(hoje, 8, 15));
        Documento("Bianca Furtado Reis", TipoDoDocumentoParaEntregar.Atestado, "Atestado de comparecimento estendido", InicioDoDocumento.PedirAoProfissional, livia, hoje.AddDays(-1),
            Em(hoje.AddDays(-3), 9, 0));
        Documento("Irene Castro Lobo", TipoDoDocumentoParaEntregar.Laudo, "Ultrassom de abdome", InicioDoDocumento.PedirAoProfissional, caio, hoje.AddDays(2), Em(hoje, 8, 41));
        Documento("Rui Valadares Neto", TipoDoDocumentoParaEntregar.ResultadoDeExame, "Exames de sangue (laboratório de fora)", InicioDoDocumento.AguardarChegar, null,
            hoje.AddDays(-2), Em(hoje.AddDays(-8), 11, 0));
        var pronto = Documento("Lucas Henrique Barros", TipoDoDocumentoParaEntregar.Laudo, "Eletrocardiograma", InicioDoDocumento.PedirAoProfissional, livia, hoje.AddDays(-1),
            Em(hoje.AddDays(-6), 9, 30));
        pronto.ChegouNaClinica(new Autor(UsuarioDaPrevia.IdFixo, "Dra. Lívia Moraes"), Em(hoje.AddDays(-3), 17, 0));
        var avisado = Documento("Helena Prado Nunes", TipoDoDocumentoParaEntregar.Receita, "Receita de uso contínuo", InicioDoDocumento.JaNaClinica, livia, null, Em(hoje.AddDays(-1), 16, 0));
        avisado.RegistrarAviso(MeioDeContato.WhatsApp, joana, Em(hoje.AddDays(-1), 16, 5));
        var esquecido = Documento("Dalva Pimentel Rocha", TipoDoDocumentoParaEntregar.Laudo, "Mamografia", InicioDoDocumento.JaNaClinica, null, null, Em(hoje.AddDays(-45), 10, 0));
        esquecido.RegistrarAviso(MeioDeContato.Telefone, joana, Em(hoje.AddDays(-44), 10, 0));
        var retirado = Documento("Davi Nogueira Paz", TipoDoDocumentoParaEntregar.Declaracao, "Declaração para a escola", InicioDoDocumento.JaNaClinica, livia, null, Em(hoje.AddDays(-2), 9, 0));
        retirado.Entregar(new DadosDaEntrega(FormaDeEntrega.Retirado, QuemRetirou.Responsavel, "Clara Nogueira Paz", "RG 00.000.432-1", null), joana, Em(hoje, 8, 5));
        var enviado = Documento("Tiago Leal Pires", TipoDoDocumentoParaEntregar.Laudo, "Ultrassom de abdome", InicioDoDocumento.JaNaClinica, caio, null, Em(hoje.AddDays(-2), 11, 0));
        enviado.Entregar(new DadosDaEntrega(FormaDeEntrega.Email, null, null, null, "tiago.exemplo@previa.exemplo"), joana, Em(hoje.AddDays(-1), 9, 0));
    }
}
