using CDML.Aplicacao.Crm;
using CDML.Dominio.Crm;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;

namespace CDML.Web.Previa;

/// <summary>
/// O CRM na prévia: o motor de verdade sobre os dados fictícios, com o envio SIMULADO (nada sai). O funil padrão e quatro
/// contatos que ainda não são pacientes (leads, telefones com DDD 99); os pacientes entram sozinhos pela agenda.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    public ICrmNaTela Crm(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new CrmSobreOMotor(new ServicoDoCrm(dados, usuario, relogio, _calendario, new EnvioSimuladoDoCrm()));
    }

    private static void SemearCrm(DadosEmMemoria d, Autor autor, DateTimeOffset agora)
    {
        var etapas = FunilPadrao.Etapas.Select((e, i) => d.Por(EtapaDoFunil.Criar(e.Nome, i + 1, e.Gatilho))).ToList();
        void Lead(string nome, string telefone, string origem, int etapa, string[] etiquetas, string nota, int diasAtras)
        {
            var quando = agora.AddDays(-diasAtras);
            var c = d.Por(ContatoDoCrm.Criar(nome, telefone, null, origem, null, etiquetas, null, etapas[etapa], autor, quando));
            d.Por(InteracaoDoCrm.Registrar(c.Id, TipoDeInteracao.Nota, nota, autor.Nome, quando));
        }

        // Consentimento de WhatsApp (regras da Meta) em metade dos pacientes com celular: a Rodada do dia tem quem avisar e quem
        // fica para ligar. Origem fictícia, com a data da semente.
        var comCelular = d.Ler<CDML.Dominio.Cadastros.Contraparte>()
            .Where(c => c.Tipo == CDML.Dominio.Cadastros.TipoDeContraparte.Paciente && !c.Consentimento.WhatsApp && c.Telefone != null)
            .OrderBy(c => c.Nome).ToList();
        foreach (var (pessoa, i) in comCelular.Select((x, i) => (x, i)).Where(t => t.i % 2 == 0))
        {
            if (!CDML.Dominio.Recepcao.TelefoneCelular.EhCelular(pessoa.Telefone)) continue;
            pessoa.DefinirConsentimento(CDML.Dominio.Cadastros.ConsentimentoDeComunicacao.Registrar(pessoa.Consentimento.Email && pessoa.Email != null, true, false,
                "Ficha assinada na recepção (prévia)", autor, agora));
        }

        Lead("Helena Duarte Fictícia", "(99) 99811-0001", "Instagram", 0, ["cardiologia"], "Pediu valores de consulta pelo direct.", 1);
        Lead("Rafael Moura Fictício", "(99) 99811-0002", "Indicação", 1, ["check-up"], "Indicado por um paciente; quer saber do check-up.", 3);
        // Uma linha do tempo com mais de uma entrada (QA do Design: conferir o desenho com 2–3 itens).
        var rafael = d.Ler<ContatoDoCrm>().First(x => x.Nome == "Rafael Moura Fictício");
        d.Por(InteracaoDoCrm.Registrar(rafael.Id, TipoDeInteracao.Ligacao, "Ligou perguntando pelo check-up; retorno combinado para sexta.", autor.Nome, agora.AddDays(-2)));
        d.Por(InteracaoDoCrm.Registrar(rafael.Id, TipoDeInteracao.Mensagem, "Mandou os exames antigos por mensagem; quer marcar de manhã.", autor.Nome, agora.AddDays(-1)));
        Lead("Beatriz Campos Fictícia", "(99) 99811-0003", "Google", 0, [], "Formulário do site: quer dermatologia.", 0);
        Lead("Otávio Lins Fictício", "(99) 99811-0004", "Convênio", 5, ["sem retorno"], "Três tentativas sem resposta.", 20);
    }
}
