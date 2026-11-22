using CDML.Dominio.Acesso;
using CDML.Dominio.Equipe;
using CDML.Dominio.Financeiro;

namespace CDML.Web.Previa;

/// <summary>
/// A equipe fictícia do chat na prévia (só dados inventados): quatro pessoas e duas conversas de exemplo com quem entrou na prévia
/// (quem abre o chat primeiro). Semeia uma vez por prévia; depois, o que a pessoa escreve fica na memória da prévia.
/// </summary>
public static class ChatDaPrevia
{
    private static readonly object Trava = new();

    public static void Semear(DadosEmMemoria dados, DateTimeOffset agora, Guid eu, string meuNome)
    {
        ArgumentNullException.ThrowIfNull(dados);
        lock (Trava)
        {
            if (dados.Ler<Conversa>().Any()) return;
            var perfil = Guid.NewGuid();
            Usuario Pessoa(string nome, string email) =>
                dados.Por(new Usuario(nome, email, perfil, "prévia-sem-senha", agora.AddDays(-30), agora.AddDays(-29)));
            var camila = Pessoa("Camila Rocha", "recepcao.ficticia@exemplo.com.br");
            var paula = Pessoa("Enf. Paula Exemplo", "enfermagem.ficticia@exemplo.com.br");
            Pessoa("Joana Exemplo", "financeiro.ficticio@exemplo.com.br");
            Pessoa("Rafael Gestor Fictício", "gerencia.ficticia@exemplo.com.br");

            var nome = string.IsNullOrWhiteSpace(meuNome) ? "Você" : meuNome;
            var autorCamila = new Autor(camila.Id, camila.Nome);

            // Privada com a recepção: a última é dela e ainda não foi lida.
            var privada = dados.Por(Conversa.Privada(autorCamila, agora.AddHours(-3)));
            dados.Por(MembroDaConversa.Entrar(privada.Id, camila.Id, camila.Nome, agora.AddHours(-3)));
            var minha = dados.Por(MembroDaConversa.Entrar(privada.Id, eu, nome, agora.AddHours(-3)));
            var m1 = dados.Por(MensagemDoChat.Enviar(privada.Id, "Bom dia! A sala 2 já está liberada para as consultas da tarde.", autorCamila, agora.AddHours(-3)));
            minha.LerAte(m1.EnviadaEm);
            dados.Por(MensagemDoChat.Enviar(privada.Id, "Pode me avisar quando terminar a reunião? Preciso fechar o caixa às 18h.", autorCamila, agora.AddMinutes(-12)));
            privada.Tocar(agora.AddMinutes(-12));

            // Grupo da manhã: lido.
            var grupo = dados.Por(Conversa.Grupo("Recepção da manhã", 2, new Autor(eu, nome), agora.AddDays(-1)));
            dados.Por(MembroDaConversa.Entrar(grupo.Id, eu, nome, agora.AddDays(-1)));
            dados.Por(MembroDaConversa.Entrar(grupo.Id, camila.Id, camila.Nome, agora.AddDays(-1)));
            var paulaNoGrupo = dados.Por(MembroDaConversa.Entrar(grupo.Id, paula.Id, paula.Nome, agora.AddDays(-1)));
            var g1 = dados.Por(MensagemDoChat.Enviar(grupo.Id, "Sala de procedimentos com 3 pacientes esperando; chamo o próximo às 9h10.", new Autor(paula.Id, paula.Nome), agora.AddDays(-1).AddHours(1)));
            paulaNoGrupo.LerAte(g1.EnviadaEm);
            grupo.Tocar(g1.EnviadaEm);
            dados.Ler<MembroDaConversa>().First(m => m.ConversaId == grupo.Id && m.UsuarioId == eu).LerAte(g1.EnviadaEm);
        }
    }
}
