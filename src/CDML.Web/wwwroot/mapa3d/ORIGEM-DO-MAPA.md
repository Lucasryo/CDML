# Mapa do corpo em 3D: origem e licença

## O modelo (asset à parte)
- Fonte: **BodyParts3D**, © The Database Center for Life Science (DBCLS), licença **CC BY-SA 2.1 JP**
  (https://dbarchive.biosciencedbc.jp/en/bodyparts3d/). Arquivo usado: `partof_BP3D_4.0_obj_99.zip` (20/11/2026).
- O que fizemos com ele: juntamos as peças de cada órgão (pele, esqueleto, cérebro, carótidas, coração, pulmões, fígado,
  estômago, rins, intestinos, bexiga), reduzimos os triângulos para o celular (cerca de 90 mil no total) e recolorimos na
  tela. O BodyParts3D não traz a superfície do pulmão, só brônquios e vasos: o pulmão é o envelope suavizado deles.
- O resultado (`modelo/corpo-bp3d.glb`, 1,7 MB, e a mesma coisa em `modelo/corpo-bp3d.glb.js` para abrir sem servidor)
  é obra derivada do modelo e **sai com a mesma licença, CC BY-SA 2.1 JP**, com este crédito. Fica separado do código.
- `modelo/corpo-3d-parado.png` (a imagem parada, para quem não tem WebGL ou pediu "reduzir movimento") também é derivada:
  mesma licença e crédito. No sistema (wwwroot/mapa3d), os pontos de demonstração do protótipo foram apagados da imagem; a
  tela e a folha A4 desenham os pontos por cima, com o estado de cada atendimento.
- Crédito na tela: no rodapé do mapa.

## O código
- O código do CDML que mostra o modelo (`js/mapa3d.js`, fonte em `ferramentas/mapa3d.src.js`) **não muda de licença**: o
  CC BY-SA vale para o modelo e as alterações nele, não para o programa que o exibe.
- Visualização: **three.js** (MIT, `js/LICENSE-three.txt`), embutido em `js/mapa3d.js`.
- `ferramentas/montar_glb.py` refaz o GLB a partir do zip do BodyParts3D (trimesh e fast-simplification, MIT).

## Não usados
- Z-Anatomy (CC BY-SA 4.0): vem como arquivo do Blender, que este servidor não abre.
- Servier Medical Art (CC BY 4.0): só tem o corpo inteiro de perfil, em 2D.
- Nada pago nem de site que proíba o uso.
