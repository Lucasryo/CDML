using CDML.Aplicacao.Recepcao.Faltas;
using CDML.Aplicacao.Recepcao.Recibos;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;

namespace CDML.Web.Previa;

/// <summary>Recepção v8 na prévia: o paciente faltoso e o recibo anual rodam o MOTOR de verdade sobre os dados fictícios em memória.</summary>
public sealed partial class RecepcaoDaPrevia
{
    public IFaltasNaTela Faltas(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new FaltasSobreOMotor(new ServicoDasFaltas(dados, usuario, relogio, _calendario));
    }

    /// <summary>O id de um paciente fictício da prévia pelo nome (os testes e a captura abrem a ficha e o recibo dele).</summary>
    public Guid IdDoPaciente(IServiceProvider sp, string nome)
    {
        var (dados, _, _) = Partes(sp);
        return dados.Ler<CDML.Dominio.Cadastros.Contraparte>().First(c => c.Nome == nome).Id;
    }

    /// <summary>O acesso do paciente ao portal sobre os dados da prévia: o mesmo serviço do sistema real; o e-mail fica desligado.</summary>
    public IAcessoDoPortalNaTela AcessoDoPortal(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new AcessoDoPortalSobreOMotor(new CDML.Aplicacao.Portal.ServicoDeAcessoDoPaciente(dados, usuario, relogio, _calendario,
            sp.GetService<CDML.Aplicacao.Acesso.IHashDeSenha>() ?? new CDML.Infraestrutura.Identidade.HashDeSenhaPbkdf2(),
            sp.GetService<CDML.Aplicacao.Portas.IEnvioDeEmail>() ?? new CDML.Web.Entrada.Sessao.EmailNaoLigado()));
    }

    /// <summary>O portal do paciente sobre os dados da prévia: o mesmo serviço do sistema real, com o PIX estático da prévia.</summary>
    public CDML.Aplicacao.Portal.IServicoDoPortalDoPaciente PortalDoPaciente(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new CDML.Aplicacao.Portal.ServicoDoPortalDoPaciente(dados, usuario, relogio, _calendario,
            sp.GetService<CDML.Aplicacao.Acesso.IHashDeSenha>() ?? new CDML.Infraestrutura.Identidade.HashDeSenhaPbkdf2(), Pix(sp));
    }

    /// <summary>Os recados internos sobre os dados da prévia (o mesmo serviço do real). Na prévia não há usuários em memória: só "Todos".</summary>
    public IRecadosInternosNaTela RecadosInternos(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new RecadosInternosSobreOMotor(new CDML.Aplicacao.Recepcao.ServicoDosRecadosInternos(dados, usuario, relogio, _calendario));
    }

    /// <summary>
    /// O chat da equipe sobre os dados da prévia (o mesmo serviço do real). A equipe fictícia entra na primeira vez, com duas
    /// conversas de exemplo, para o chat não abrir vazio para quem conhece o sistema.
    /// </summary>
    public IChatNaTela Chat(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        ChatDaPrevia.Semear(dados, relogio.Agora, usuario.Id ?? UsuarioDaPrevia.IdFixo, usuario.Nome);
        return new ChatSobreOMotor(new CDML.Aplicacao.Recepcao.ServicoDoChat(dados, usuario, relogio, _calendario), sp.GetRequiredService<CDML.Web.Moldura.CanalDoChat>());
    }

    /// <summary>O treinamento na prévia: o mesmo serviço, sobre os dados fictícios; os vídeos vêm da pasta configurada (ou nenhum).</summary>
    public ITreinamentoNaTela Treinamento(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        var catalogo = sp.GetService<CDML.Aplicacao.Treinamento.ICatalogoDoTreinamento>() ?? CDML.Aplicacao.Treinamento.CatalogoVazioDoTreinamento.Instancia;
        return new TreinamentoSobreOMotor(new CDML.Aplicacao.Treinamento.ServicoDoTreinamento(dados, usuario, relogio, catalogo));
    }

    /// <summary>O seletor "Profissional" do consultório sobre os dados da prévia (os profissionais da agenda fictícia).</summary>
    public IVisaoDoConsultorioNaTela VisaoDoConsultorio(IServiceProvider sp)
    {
        var (dados, usuario, _) = Partes(sp);
        return new VisaoDoConsultorioSobreOMotor(new CDML.Aplicacao.Consultorio.ServicoDaVisaoDoConsultorio(dados, usuario));
    }

    public IReciboAnualNaTela ReciboAnual(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new ReciboAnualSobreOMotor(new ServicoDoReciboAnual(dados, usuario, relogio, _calendario, new LeituraDosPagamentosPeloBalcao(dados)));
    }
}
