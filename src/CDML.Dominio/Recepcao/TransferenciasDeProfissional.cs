namespace CDML.Dominio.Recepcao;

// v111, junção de profissionais duplicados: o vínculo passa para o cadastro que fica. Aqui, e não nos arquivos das duas
// entidades, porque eles já passam do orçamento de tamanho (o que passa de 800 linhas não cresce).

public sealed partial class PrecoDoParticular
{
    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;
}

public sealed partial class RegraDeRetencao
{
    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;
}
