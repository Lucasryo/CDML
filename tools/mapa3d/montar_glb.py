# Monta o corpo.glb do mapa 3D a partir do BodyParts3D (CC BY-SA 2.1 JP): junta as peças de cada órgão, reduz os
# triângulos para o celular e grava um GLB com uma malha por órgão (nome "chave__n"). O GLB é obra derivada do modelo:
# sai com a mesma licença e o crédito (ORIGEM-DO-MAPA.md). Uso: python3 -I montar_glb.py <zip> <elementos.txt> <saida.glb>
import sys, zipfile, io, numpy as np, trimesh, fast_simplification

zip_path, elem_path, saida = sys.argv[1:4]
GRUPOS = {  # chave: (conceitos FMA, faces alvo)
    'pele': (['FMA7163'], 30000),
    'osso': (['FMA23881', 'FMA23130','FMA23131','FMA23464','FMA23465','FMA23467','FMA23468','FMA24474','FMA24475','FMA24477','FMA24478','FMA24480','FMA24481'], 26000),
    'cerebro': (['FMA50801'], 5000),
    'carotidas': (['FMA3941', 'FMA4058'], 1500),
    'coracao': (['FMA7088'], 5000),
    'pulmoes': (['FMA7309', 'FMA7310'], 6000),
    'figado': (['FMA7197'], 4000),
    'estomago': (['FMA7148'], 3000),
    'rins': (['FMA7204', 'FMA7205'], 3000),
    'intestinos': (['FMA7200', 'FMA7201'], 9000),
    'pelve': (['FMA15900'], 1500),
}
elem = {}
nomes_do_fj = {}
for _l in open(elem_path, encoding='utf-8').read().splitlines()[1:]:
    _c, _n, _f = _l.split('\t'); nomes_do_fj.setdefault(_f, set()).add(_n)
def so_tecido(f):  # tira árvore brônquica e vasos do pulmão: fica o parênquima, com volume
    return not any(p in n for n in nomes_do_fj.get(f, ()) for p in ('bronch', 'artery', 'vein', 'arterial', 'venous'))
for linha in open(elem_path, encoding='utf-8').read().splitlines()[1:]:
    c, _, f = linha.split('\t'); elem.setdefault(c, []).append(f)
z = zipfile.ZipFile(zip_path); nomes = {n.rsplit('/', 1)[-1].split('.')[0]: n for n in z.namelist() if n.endswith('.obj')}
# BodyParts3D: Z para cima (mm). three.js: Y para cima. Gira -90° em X.
rot = trimesh.transformations.rotation_matrix(-np.pi / 2, [1, 0, 0])
cena = trimesh.Scene()
for chave, (conceitos, alvo) in GRUPOS.items():
    partes = []; origem = []
    vistos = set()
    for c in conceitos:
        for f in elem.get(c, []):
            if f in vistos or f not in nomes: continue
            vistos.add(f)
            m = trimesh.load(io.BytesIO(z.read(nomes[f])), file_type='obj', force='mesh', process=True)
            if len(m.faces): partes.append(m); origem.append(c)
    if not partes: print('faltou', chave); continue
    if chave == 'pulmoes':  # o BodyParts3D não tem a superfície do pulmão: o envelope dos brônquios e vasos de cada lado, suavizado
        lados = []
        for c in conceitos:
            pts = np.vstack([p.vertices for p, cc in zip(partes, origem) if cc == c])
            h = trimesh.convex.convex_hull(pts).subdivide().subdivide()
            trimesh.smoothing.filter_taubin(h, iterations=30)
            lados.append(h)
        partes = lados
    m = trimesh.util.concatenate(partes); m.merge_vertices()
    v, f = m.vertices.astype(np.float32), m.faces.astype(np.int32)
    if len(f) > alvo:
        v, f = fast_simplification.simplify(v, f, target_reduction=1 - alvo / len(f))
    m = trimesh.Trimesh(v, f, process=True); m.apply_transform(rot)
    cena.add_geometry(m, node_name=f'{chave}__0', geom_name=f'{chave}__0')
    print(chave, len(vistos), 'peças', len(m.faces), 'faces')
open(saida, 'wb').write(cena.export(file_type='glb'))
print('glb', round(len(open(saida, 'rb').read()) / 1e6, 2), 'MB')
