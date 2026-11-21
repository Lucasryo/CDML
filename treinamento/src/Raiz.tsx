import { Composition } from 'remotion';
import { VideoDeTreinamento, type Dados } from './VideoDeTreinamento';
import { FPS, linhaDoTempo } from './tempo.js';

const exemplo: Dados = {
  id: 'exemplo', titulo: 'Exemplo', resumo: 'Resumo', categoria: 'Agenda', proximo: null,
  largura: 1366, altura: 800, pasta: 'capturas/exemplo', passos: [],
};

export const Raiz: React.FC = () => (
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
);
