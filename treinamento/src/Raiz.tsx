import { Composition, Still } from 'remotion';
import { Capa, type DadosDaCapa } from './Capa';
import { VideoDeTreinamento, type Dados } from './VideoDeTreinamento';
import { FPS, linhaDoTempo } from './tempo.js';

const exemplo: Dados = {
  id: 'exemplo', titulo: 'Exemplo', resumo: 'Resumo', categoria: 'Agenda', proximo: null,
  largura: 1366, altura: 800, pasta: 'capturas/exemplo', passos: [],
};

const capaExemplo: DadosDaCapa = {
  titulo: 'Exemplo', categoria: 'Primeiros passos', perfil: 'Recepção', passos: 6, duracao: '40 s',
  pasta: 'capturas/exemplo', imagem: '01.png', largura: 1920, altura: 1080, destaque: null, anel: true,
};

export const Raiz: React.FC = () => (
  <>
  <Still id="Capa" component={Capa} width={1280} height={720} defaultProps={{ capa: capaExemplo }} />
  <Composition
    id="Treinamento"
    component={VideoDeTreinamento}
    width={1920}
    height={1080}
    fps={FPS}
    durationInFrames={300}
    defaultProps={{ dados: exemplo }}
    calculateMetadata={({ props }) => ({ durationInFrames: linhaDoTempo(props.dados.passos).total })}
  />
  </>
);
