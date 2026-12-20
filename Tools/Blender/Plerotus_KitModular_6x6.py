# ==============================================================================
# LEAVING PLEROTUS — Kit Modular 6m x 6m (100% Sem Sobreposição + Anti-Void)
# ==============================================================================
# Como usar no Blender (3.6+ / 4.x):
#   1. Abra o Blender -> aba "Scripting" -> Open -> selecione este arquivo.
#   2. Clique em "Run Script" (Alt + P).
#   3. Coloque a viewport em "Material Preview" (Z -> Material Preview).
#
# Arquitetura limpa desta v4:
#   • TODOS os 11 blocos ficam 100% contidos no seu quadrado exato de 6m x 6m
#     ([-3, +3] x [-3, +3]) -> ZERO peças se sobrepondo e ZERO Z-fighting!
#   • Bloco coringa "Tile_00_Paredao_Cheio": bloco 6x6 sólido inteiro na altura
#     da parede (+0.85m) para cercar a sala (ex.: 2 anéis = 12m anti-void!).
#   • Piso 100% plano, espessura sólida de 0.80m, quads limpos de 12.5cm
#     (pronto pra Sculpt / Draw Sharp) e UV planar 1:1 (pronto pra pintura à mão).
#   • Setas/retas ciano de conexão em "00_Guias_Conexao" (oculte no olhinho).
#   • EXPORTAR_FBX = True exporta APENAS os 11 blocos base em (0, 0, 0) p/ Unity!
# ==============================================================================

import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix

# ------------------------------------------------------------------------------
# CONFIGURAÇÕES PRINCIPAIS
# ------------------------------------------------------------------------------
TILE_SIZE = 6.0           # Footprint exato de TODOS os blocos (6m x 6m)
HALF = TILE_SIZE * 0.5    # 3.0m

STEP = 0.125              # Quads de 12.5cm (48x48 quads por bloco -> ótimo p/ sculpt!)
GRID_DIV = int(round(TILE_SIZE / STEP))   # 48

BEVEL_CELLS = 4           # 4 * 0.125m = 0.50m de transição suave do piso até a parede
BEVEL_WIDTH = BEVEL_CELLS * STEP          # 0.50m (sobe de +2.50m até +3.00m)
FLOOR_END = HALF - BEVEL_WIDTH            # +2.50m

WALL_HEIGHT = 0.85        # Altura exata da borda/paredão (todos os blocos casam em +0.85m!)
FLOOR_THICKNESS = 0.80    # Espessura sólida para baixo (Z = -0.80m) p/ aguentar Draw Sharp
CURVE_SEGMENTS = 48       # Segmentos na curva 90° do Canto Circular (bem suave!)
PREVIEW_ANTIVOID_RINGS = 2  # Quantos anéis de Tile_00_Paredao_Cheio cercam a sala exemplo (2 = 12m!)

# Exportação automática em FBX (mude para True quando quiser mandar os 11 blocos pra Unity)
EXPORTAR_FBX = False
PASTA_EXPORT_FBX = r"C:\Users\vicen\Documents\GitHub\RogueLikeProject\Assets\_Project\Enviroment\Map\KitModular_6x6\FBX"

# ------------------------------------------------------------------------------
# COLEÇÕES E MATERIAIS (compatível com Blender 3.6 e 4.x)
# ------------------------------------------------------------------------------
def get_or_recreate_collection(name):
    if name in bpy.data.collections:
        col = bpy.data.collections[name]
        for obj in list(col.objects):
            bpy.data.objects.remove(obj, do_unlink=True)
        return col
    col = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(col)
    return col


def make_material(name, rgba, roughness=0.85, emission=None):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = None
    for node in nt.nodes:
        if node.type == 'BSDF_PRINCIPLED':
            bsdf = node
            break
    if bsdf is None:
        bsdf = nt.nodes.new('ShaderNodeBsdfPrincipled')
    bsdf.inputs['Base Color'].default_value = rgba
    bsdf.inputs['Roughness'].default_value = roughness
    if emission is not None:
        if 'Emission Color' in bsdf.inputs:
            bsdf.inputs['Emission Color'].default_value = emission
            bsdf.inputs['Emission Strength'].default_value = 1.8
        elif 'Emission' in bsdf.inputs:
            bsdf.inputs['Emission'].default_value = emission
    return mat


def create_materials():
    m_piso   = make_material("M_Piso_Base",     (0.140, 0.125, 0.245, 1.0), roughness=0.88)
    m_parede = make_material("M_Parede_Base",   (0.095, 0.085, 0.185, 1.0), roughness=0.90)
    m_lado   = make_material("M_Bloco_Lateral", (0.045, 0.040, 0.090, 1.0), roughness=0.95)
    m_seta   = make_material("M_Guia_Conexao",  (0.050, 0.850, 1.000, 1.0), roughness=0.30,
                             emission=(0.050, 0.850, 1.000, 1.0))
    m_limite = make_material("M_Guia_Parede",   (1.000, 0.300, 0.250, 1.0), roughness=0.40,
                             emission=(1.000, 0.300, 0.250, 1.0))
    m_ref    = make_material("M_RefAstronauta", (0.200, 0.900, 0.720, 1.0), roughness=0.45)
    return [m_piso, m_parede, m_lado], m_seta, m_limite, m_ref


# ------------------------------------------------------------------------------
# PERFIL SUAVE DA BORDA (0.00m -> WALL_HEIGHT EXATO EM +3.00m)
# ------------------------------------------------------------------------------
def smoothstep(t):
    t = max(0.0, min(1.0, t))
    return t * t * (3.0 - 2.0 * t)


def wall_z_from_dist(d):
    """
    Altura Z da superfície superior em função da distância d além do piso jogável (+2.50m):
      • d <= 0.00m: piso plano em Z = 0.00m.
      • 0.00m < d < 0.50m: subida chanfrada suave até WALL_HEIGHT.
      • d >= 0.50m: topo plano exato em Z = WALL_HEIGHT (+0.85m), casando 100%
        com Tile_00_Paredao_Cheio sem degrau nem fresta!
    """
    if d <= 0.0:
        return 0.0
    if d >= BEVEL_WIDTH:
        return WALL_HEIGHT
    return WALL_HEIGHT * smoothstep(d / BEVEL_WIDTH)


# ------------------------------------------------------------------------------
# FECHAMENTO SÓLIDO (ESPESSURA 0.80m) + UV PLANAR 1:1 + FINALIZAÇÃO
# ------------------------------------------------------------------------------
def solidify_surface_to_block(bm, bottom_z=-FLOOR_THICKNESS):
    top_verts = list(bm.verts)
    top_faces = list(bm.faces)
    boundary_edges = [e for e in bm.edges if len(e.link_faces) == 1]

    bot_map = {}
    for v in top_verts:
        bot_map[v] = bm.verts.new((v.co.x, v.co.y, bottom_z))

    for f in top_faces:
        bverts = [bot_map[v] for v in reversed(f.verts)]
        try:
            bf = bm.faces.new(bverts)
            bf.material_index = 2  # M_Bloco_Lateral
        except ValueError:
            pass

    for e in boundary_edges:
        f_top = e.link_faces[0]
        v0, v1 = e.verts[0], e.verts[1]
        f_verts = list(f_top.verts)
        idx0 = f_verts.index(v0)
        idx1 = f_verts.index(v1)
        if (idx0 + 1) % len(f_verts) == idx1:
            quad = (v1, v0, bot_map[v0], bot_map[v1])
        else:
            quad = (v0, v1, bot_map[v1], bot_map[v0])
        try:
            sf = bm.faces.new(quad)
            sf.material_index = 2  # M_Bloco_Lateral
        except ValueError:
            pass


def apply_planar_uvs(bm):
    """UV planar top-down limpa (0..1 = 6m x 6m) pra pintura/textura à mão sem distorção."""
    uv_layer = bm.loops.layers.uv.verify()
    for f in bm.faces:
        for loop in f.loops:
            co = loop.vert.co
            u = (co.x + HALF) / TILE_SIZE
            v = (co.y + HALF) / TILE_SIZE
            loop[uv_layer].uv = (u, v)


def assign_top_mat(bm, floor_cutoff=0.005):
    for f in bm.faces:
        max_z = max(v.co.z for v in f.verts)
        f.material_index = 1 if max_z > floor_cutoff else 0


def finalize_solid_tile(name, bm, materials, collection, location=(0.0, 0.0, 0.0)):
    solidify_surface_to_block(bm, bottom_z=-FLOOR_THICKNESS)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0004)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_planar_uvs(bm)

    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()

    # Smooth nas faces inclinadas/curvas da parede; piso plano e laterais nítidos
    for poly in mesh.polygons:
        poly.use_smooth = (poly.material_index == 1)

    for mat in materials:
        mesh.materials.append(mat)

    obj = bpy.data.objects.new(name, mesh)
    obj.location = location
    collection.objects.link(obj)
    return obj


# ------------------------------------------------------------------------------
# CONSTRUTORES DOS 11 BLOCOS BASE (TODOS 100% DENTRO DE 6m x 6m!)
# ------------------------------------------------------------------------------
def build_grid_tile(name, mode, materials, collection, location):
    """
    Constrói blocos estritamente 6m x 6m (48x48 quads de 0.125m):
      - 'SOLID_WALL':     Tile_00_Paredao_Cheio (todo elevado em +0.85m -> anti-void!)
      - 'CENTER':         Tile_01_Centro_Plano (4 lados abertos)
      - 'EDGE':           Tile_02_Borda_Reta (parede no Leste +X)
      - 'CORNER_SQ':      Tile_03_Canto_Quadrado (paredes Norte +Y e Leste +X)
      - 'DIAGONAL':       Tile_05_Diagonal (chanfro 45° liso + canto NE cheio em +0.85m)
      - 'INNER_CORNER':   Tile_06_Canto_Interno (1 quina interna no vértice NE)
      - 'CORRIDOR_MOUTH': Tile_06B_Boca_Corredor (2 quinas internas no Norte p/ Corredor 6m)
      - 'CORRIDOR':       Tile_07_Corredor (paredes Leste e Oeste; aberto N/S)
      - 'DEAD_END':       Tile_08_Beco_DeadEnd (3 paredes N/E/W com fundo suave; aberto Sul)
      - 'CORRIDOR_TURN':  Tile_09_Curva_Corredor (curva 90° suave NE + quina interna SW)
    """
    bm = bmesh.new()
    coords = [-HALF + i * STEP for i in range(GRID_DIV + 1)]
    verts = {}

    for ix, x in enumerate(coords):
        for iy, y in enumerate(coords):
            if mode == 'SOLID_WALL':
                z = WALL_HEIGHT
            elif mode == 'CENTER':
                z = 0.0
            elif mode == 'EDGE':
                z = wall_z_from_dist(x - FLOOR_END)
            elif mode == 'CORNER_SQ':
                z = wall_z_from_dist(max(x - FLOOR_END, y - FLOOR_END))
            elif mode == 'DIAGONAL':
                # x + y = -0.50 -> início do bevel; x + y = 0.00 -> topo exato +0.85m
                # Nas bordas Sul (y=-3) e Oeste (x=-3), coincide 100% com EDGE!
                z = wall_z_from_dist(x + y + BEVEL_WIDTH)
            elif mode == 'INNER_CORNER':
                dx = x - FLOOR_END
                dy = y - FLOOR_END
                if dx > 0.0 and dy > 0.0:
                    if abs(y - HALF) < 1e-4:
                        d_eff = dx
                    elif abs(x - HALF) < 1e-4:
                        d_eff = dy
                    else:
                        d_eff = min(BEVEL_WIDTH, math.hypot(dx, dy))
                    z = wall_z_from_dist(d_eff)
                else:
                    z = 0.0
            elif mode == 'CORRIDOR_MOUTH':
                dy = y - FLOOR_END
                d_eff = 0.0
                if dy > 0.0:
                    for dx in (x - FLOOR_END, -FLOOR_END - x):
                        if dx > 0.0:
                            if abs(y - HALF) < 1e-4:
                                d_eff = max(d_eff, dx)
                            elif abs(abs(x) - HALF) < 1e-4:
                                d_eff = max(d_eff, dy)
                            else:
                                d_eff = max(d_eff, min(BEVEL_WIDTH, math.hypot(dx, dy)))
                z = wall_z_from_dist(d_eff)
            elif mode == 'CORRIDOR':
                z = wall_z_from_dist(max(x - FLOOR_END, -FLOOR_END - x))
            elif mode == 'DEAD_END':
                d_e = x - FLOOR_END
                d_w = -FLOOR_END - x
                d_n = y - FLOOR_END
                if y > 0.0 and abs(x) > 0.0:
                    d_round = math.hypot(max(0.0, abs(x) - (FLOOR_END - 1.2)), max(0.0, y - (FLOOR_END - 1.2))) - 1.2
                    z = wall_z_from_dist(max(d_e, d_w, d_n, d_round))
                else:
                    z = wall_z_from_dist(max(d_e, d_w, d_n))
            elif mode == 'CONCAVE_CORNER':
                r = math.hypot(FLOOR_END - x, FLOOR_END - y)
                z = wall_z_from_dist(max(5.5 - r, x - FLOOR_END, y - FLOOR_END))
            elif mode == 'CORRIDOR_TURN':
                if x > 0.0 and y > 0.0:
                    d_outer = math.hypot(x, y) - FLOOR_END
                else:
                    d_outer = max(x - FLOOR_END, y - FLOOR_END)

                d_inner = 0.0
                dx_sw = -FLOOR_END - x
                dy_sw = -FLOOR_END - y
                if dx_sw > 0.0 and dy_sw > 0.0:
                    if abs(y - (-HALF)) < 1e-4:
                        d_inner = dx_sw
                    elif abs(x - (-HALF)) < 1e-4:
                        d_inner = dy_sw
                    else:
                        d_inner = min(BEVEL_WIDTH, math.hypot(dx_sw, dy_sw))
                z = wall_z_from_dist(max(d_outer, d_inner))

            verts[(ix, iy)] = bm.verts.new((x, y, z))

    floor_diag_start = GRID_DIV - BEVEL_CELLS  # 44
    for ix in range(GRID_DIV):
        for iy in range(GRID_DIV):
            if mode == 'DIAGONAL' and floor_diag_start <= (ix + iy) < GRID_DIV:
                # Divide o quad exatamente ao longo da linha de contorno 45° (bevel 100% liso!)
                bm.faces.new((verts[(ix, iy)], verts[(ix + 1, iy)], verts[(ix, iy + 1)]))
                bm.faces.new((verts[(ix + 1, iy)], verts[(ix + 1, iy + 1)], verts[(ix, iy + 1)]))
            else:
                bm.faces.new((
                    verts[(ix, iy)],
                    verts[(ix + 1, iy)],
                    verts[(ix + 1, iy + 1)],
                    verts[(ix, iy + 1)],
                ))

    assign_top_mat(bm)
    return finalize_solid_tile(name, bm, materials, collection, location)


def build_circular_corner_tile(name, materials, collection, location):
    """
    Tile_04_Canto_Circular (100% contido em 6m x 6m!):
      • Piso plano em quarto de círculo suave (48 segmentos, raio 5.50m centrado em -3,-3).
      • Subida suave de 0.50m (raio 5.50m -> 6.00m, Z = 0.00 -> +0.85m).
      • Canto externo NE preenchido no nível exato Z = +0.85m até x=+3.0 e y=+3.0,
        casando 100% com Tile_00_Paredao_Cheio e Tile_02_Borda_Reta sem sobreposição!
    """
    bm = bmesh.new()
    inner_total = GRID_DIV  # 48 anéis (r = 6.00m)
    outer_rings = 8         # 8 anéis preenchendo a quina externa NE até (+3, +3)

    origin_v = bm.verts.new((-HALF, -HALF, 0.0))
    ring_verts = {}

    # 1) Piso circular + bevel suave (ir = 1..48)
    for ia in range(CURVE_SEGMENTS + 1):
        ang = (math.pi * 0.5) * (ia / float(CURVE_SEGMENTS))
        ca, sa = math.cos(ang), math.sin(ang)
        for ir in range(1, inner_total + 1):
            r = ir * STEP
            d_wall = r - (TILE_SIZE - BEVEL_WIDTH)  # r - 5.50m
            z = wall_z_from_dist(d_wall)
            ring_verts[(ir, ia)] = bm.verts.new((-HALF + r * ca, -HALF + r * sa, z))

    # 2) Quina externa NE até x=+3.0 / y=+3.0 (toda em Z = +0.85m exato!)
    for ia in range(CURVE_SEGMENTS + 1):
        ang = (math.pi * 0.5) * (ia / float(CURVE_SEGMENTS))
        ca, sa = math.cos(ang), math.sin(ang)
        r_max = TILE_SIZE / max(ca, sa)
        for k in range(1, outer_rings + 1):
            ir = inner_total + k
            if ia == 0 or ia == CURVE_SEGMENTS:
                # Pontas tangentes já estão exatamente em (+3,-3) e (-3,+3) -> reutiliza o vértice!
                ring_verts[(ir, ia)] = ring_verts[(inner_total, ia)]
            else:
                t = k / float(outer_rings)
                r = TILE_SIZE + (r_max - TILE_SIZE) * t
                ring_verts[(ir, ia)] = bm.verts.new((-HALF + r * ca, -HALF + r * sa, WALL_HEIGHT))

    # Leque no vértice SW (-3, -3)
    for ia in range(CURVE_SEGMENTS):
        bm.faces.new((origin_v, ring_verts[(1, ia)], ring_verts[(1, ia + 1)]))

    # Faces dos anéis internos + quina NE (evitando faces degeneradas nas duas pontas tangentes)
    total_rings = inner_total + outer_rings
    for ir in range(1, total_rings):
        for ia in range(CURVE_SEGMENTS):
            v00 = ring_verts[(ir, ia)]
            v10 = ring_verts[(ir + 1, ia)]
            v11 = ring_verts[(ir + 1, ia + 1)]
            v01 = ring_verts[(ir, ia + 1)]
            unique_v = []
            for v in (v00, v10, v11, v01):
                if not unique_v or unique_v[-1] != v:
                    unique_v.append(v)
            if len(unique_v) >= 2 and unique_v[0] == unique_v[-1]:
                unique_v.pop()
            if len(unique_v) >= 3:
                try:
                    bm.faces.new(tuple(unique_v))
                except ValueError:
                    pass

    assign_top_mat(bm)
    return finalize_solid_tile(name, bm, materials, collection, location)


# ------------------------------------------------------------------------------
# SETINHAS E RETAS DE CONEXÃO (Coleção separada "00_Guias_Conexao")
# ------------------------------------------------------------------------------
def add_arrow_2d(bm, origin, direction, length=0.75, shaft_w=0.14, head_w=0.38, head_len=0.34, z=0.03):
    d = direction.normalized()
    p = Vector((-d.y, d.x, 0.0))
    o = Vector((origin.x, origin.y, z))

    shaft_len = length - head_len
    hw_s = shaft_w * 0.5
    hw_h = head_w * 0.5

    v0 = bm.verts.new(o - p * hw_s)
    v1 = bm.verts.new(o + p * hw_s)
    v2 = bm.verts.new(o + d * shaft_len + p * hw_s)
    v3 = bm.verts.new(o + d * shaft_len - p * hw_s)
    bm.faces.new((v0, v1, v2, v3))

    h0 = bm.verts.new(o + d * shaft_len - p * hw_h)
    h1 = bm.verts.new(o + d * shaft_len + p * hw_h)
    h2 = bm.verts.new(o + d * length)
    bm.faces.new((h0, h1, h2))


def add_strip_2d(bm, p0, p1, width=0.07, z=0.025, mat_index=0):
    d = (p1 - p0)
    if d.length < 1e-4:
        return
    d.normalize()
    n = Vector((-d.y, d.x, 0.0)) * (width * 0.5)
    v0 = bm.verts.new(Vector((p0.x, p0.y, z)) - n)
    v1 = bm.verts.new(Vector((p1.x, p1.y, z)) - n)
    v2 = bm.verts.new(Vector((p1.x, p1.y, z)) + n)
    v3 = bm.verts.new(Vector((p0.x, p0.y, z)) + n)
    f = bm.faces.new((v0, v1, v2, v3))
    f.material_index = mat_index


def create_connection_guide_for_tile(tile_obj, open_sides, wall_mode, mat_seta, mat_limite, guide_col):
    bm = bmesh.new()

    side_defs = {
        'N': (Vector((-HALF, HALF, 0)), Vector((HALF, HALF, 0)),   Vector((0,  HALF - 0.15, 0)), Vector((0,  1, 0))),
        'S': (Vector((-HALF, -HALF, 0)), Vector((HALF, -HALF, 0)), Vector((0, -HALF + 0.15, 0)), Vector((0, -1, 0))),
        'E': (Vector((HALF, -HALF, 0)), Vector((HALF, HALF, 0)),   Vector(( HALF - 0.15, 0, 0)), Vector(( 1, 0, 0))),
        'W': (Vector((-HALF, -HALF, 0)), Vector((-HALF, HALF, 0)), Vector((-HALF + 0.15, 0, 0)), Vector((-1, 0, 0))),
    }

    for side in open_sides:
        p0, p1, mid, dir_v = side_defs[side]
        if wall_mode in ('EDGE', 'CORNER_SQ', 'CORNER_ROUND', 'DIAGONAL', 'INNER_CORNER'):
            if side == 'S' and wall_mode != 'INNER_CORNER':
                p1 = Vector((FLOOR_END, -HALF, 0))
            if side == 'N' and wall_mode in ('EDGE', 'INNER_CORNER'):
                p1 = Vector((FLOOR_END, HALF, 0))
            if side == 'W' and wall_mode in ('CORNER_SQ', 'CORNER_ROUND', 'DIAGONAL'):
                p1 = Vector((-HALF, FLOOR_END, 0))
            if side == 'E' and wall_mode == 'INNER_CORNER':
                p1 = Vector((HALF, FLOOR_END, 0))
        elif wall_mode == 'CORRIDOR_MOUTH':
            if side == 'N':
                p0, p1 = Vector((-FLOOR_END, HALF, 0)), Vector((FLOOR_END, HALF, 0))
            elif side == 'W':
                p1 = Vector((-HALF, FLOOR_END, 0))
            elif side == 'E':
                p1 = Vector((HALF, FLOOR_END, 0))
        elif wall_mode == 'CORRIDOR':
            if side == 'N':
                p0, p1 = Vector((-FLOOR_END, HALF, 0)), Vector((FLOOR_END, HALF, 0))
            elif side == 'S':
                p0, p1 = Vector((-FLOOR_END, -HALF, 0)), Vector((FLOOR_END, -HALF, 0))
        elif wall_mode == 'DEAD_END':
            if side == 'S':
                p0, p1 = Vector((-FLOOR_END, -HALF, 0)), Vector((FLOOR_END, -HALF, 0))
        elif wall_mode == 'CORRIDOR_TURN':
            if side == 'S':
                p0, p1 = Vector((-FLOOR_END, -HALF, 0)), Vector((FLOOR_END, -HALF, 0))
            elif side == 'W':
                p0, p1 = Vector((-HALF, -FLOOR_END, 0)), Vector((-HALF, FLOOR_END, 0))
        add_strip_2d(bm, p0, p1, width=0.075, z=0.025, mat_index=0)
        add_arrow_2d(bm, mid - dir_v * 0.55, dir_v, length=0.70, z=0.032)

    if wall_mode == 'SOLID_WALL':
        # X vermelho no topo indicando que é bloco fechado anti-void
        z_top = WALL_HEIGHT + 0.025
        add_strip_2d(bm, Vector((-1.4, -1.4, 0)), Vector(( 1.4,  1.4, 0)), width=0.10, z=z_top, mat_index=1)
        add_strip_2d(bm, Vector((-1.4,  1.4, 0)), Vector(( 1.4, -1.4, 0)), width=0.10, z=z_top, mat_index=1)
    elif wall_mode == 'EDGE':
        add_strip_2d(bm, Vector((FLOOR_END, -HALF, 0)), Vector((FLOOR_END, HALF, 0)), width=0.06, z=0.025, mat_index=1)
    elif wall_mode == 'CORNER_SQ':
        add_strip_2d(bm, Vector((FLOOR_END, -HALF, 0)), Vector((FLOOR_END, FLOOR_END, 0)), width=0.06, z=0.025, mat_index=1)
        add_strip_2d(bm, Vector((FLOOR_END, FLOOR_END, 0)), Vector((-HALF, FLOOR_END, 0)), width=0.06, z=0.025, mat_index=1)
    elif wall_mode == 'DIAGONAL':
        add_strip_2d(bm, Vector((FLOOR_END, -HALF, 0)), Vector((-HALF, FLOOR_END, 0)), width=0.06, z=0.025, mat_index=1)
    elif wall_mode == 'CORNER_ROUND':
        r_f = TILE_SIZE - BEVEL_WIDTH
        for i in range(16):
            a0 = (math.pi * 0.5) * (i / 16.0)
            a1 = (math.pi * 0.5) * ((i + 1) / 16.0)
            p0 = Vector((-HALF + r_f * math.cos(a0), -HALF + r_f * math.sin(a0), 0))
            p1 = Vector((-HALF + r_f * math.cos(a1), -HALF + r_f * math.sin(a1), 0))
            add_strip_2d(bm, p0, p1, width=0.06, z=0.025, mat_index=1)
    elif wall_mode == 'CORRIDOR':
        add_strip_2d(bm, Vector((-FLOOR_END, -HALF, 0)), Vector((-FLOOR_END, HALF, 0)), width=0.06, z=0.025, mat_index=1)
        add_strip_2d(bm, Vector(( FLOOR_END, -HALF, 0)), Vector(( FLOOR_END, HALF, 0)), width=0.06, z=0.025, mat_index=1)
    elif wall_mode == 'DEAD_END':
        add_strip_2d(bm, Vector((-FLOOR_END, -HALF, 0)), Vector((-FLOOR_END, FLOOR_END, 0)), width=0.06, z=0.025, mat_index=1)
        add_strip_2d(bm, Vector((-FLOOR_END, FLOOR_END, 0)), Vector((FLOOR_END, FLOOR_END, 0)), width=0.06, z=0.025, mat_index=1)
        add_strip_2d(bm, Vector((FLOOR_END, FLOOR_END, 0)), Vector((FLOOR_END, -HALF, 0)), width=0.06, z=0.025, mat_index=1)
    elif wall_mode == 'CORRIDOR_TURN':
        add_strip_2d(bm, Vector((FLOOR_END, -HALF, 0)), Vector((FLOOR_END, 0.0, 0)), width=0.06, z=0.025, mat_index=1)
        add_strip_2d(bm, Vector((0.0, FLOOR_END, 0)), Vector((-HALF, FLOOR_END, 0)), width=0.06, z=0.025, mat_index=1)
        for i in range(12):
            a0 = (math.pi * 0.5) * (i / 12.0)
            a1 = (math.pi * 0.5) * ((i + 1) / 12.0)
            p0 = Vector((FLOOR_END * math.cos(a0), FLOOR_END * math.sin(a0), 0))
            p1 = Vector((FLOOR_END * math.cos(a1), FLOOR_END * math.sin(a1), 0))
            add_strip_2d(bm, p0, p1, width=0.06, z=0.025, mat_index=1)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(f"Guia_{tile_obj.name}_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(mat_seta)
    mesh.materials.append(mat_limite)

    g_obj = bpy.data.objects.new(f"Guia_{tile_obj.name}", mesh)
    g_obj.parent = tile_obj
    g_obj.location = (0.0, 0.0, 0.0)
    guide_col.objects.link(g_obj)
    return g_obj


# ------------------------------------------------------------------------------
# BONECO DE REFERÊNCIA + SALA PREVIEW 100% SEM SOBREPOSIÇÃO (+ ANEL ANTI-VOID!)
# ------------------------------------------------------------------------------
def create_astronaut_scale_ref(material, collection, location):
    bm = bmesh.new()
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=20,
        radius1=0.32, radius2=0.28, depth=1.28,
        matrix=Matrix.Translation((0.0, 0.0, 0.64))
    )
    bmesh.ops.create_uvsphere(
        bm, u_segments=20, v_segments=14, radius=0.26,
        matrix=Matrix.Translation((0.0, 0.0, 1.54))
    )
    mesh = bpy.data.meshes.new("Ref_Astronauta_1.8m_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(material)

    obj = bpy.data.objects.new("Ref_Astronauta_1.8m", mesh)
    obj.location = location
    collection.objects.link(obj)
    return obj


def build_preview_room(tiles, ref_mat, preview_col, antivoid_col):
    """
    Monta uma dungeon exemplo completa usando TODOS os 11 blocos (instâncias linkadas):
      • ZERO peças se sobrepondo e ZERO Z-fighting!
      • Preenche automaticamente todas as células vazias ao redor com 2 anéis (12m)
        de Tile_00_Paredao_Cheio na coleção separada "02B_Preview_AntiVoid"!
    """
    layout = [
        # Corredor largo entrando pelo Norte
        (1, 3, 'EDGE',           180),
        (2, 3, 'EDGE',             0),

        # Linha Norte da Arena (Canto Circular + 2 Cantos Internos + Diagonal)
        (0, 2, 'CORNER_ROUND',    90),
        (1, 2, 'INNER_CORNER',    90),
        (2, 2, 'INNER_CORNER',     0),
        (3, 2, 'DIAGONAL',         0),

        # Miolo da Arena + Boca de Corredor -> Corredor 6m -> Curva 90° -> DeadEnd
        (0, 1, 'EDGE',           180),
        (1, 1, 'CENTER',           0),
        (2, 1, 'CENTER',          90),
        (3, 1, 'CORRIDOR_MOUTH', 270),
        (4, 1, 'CORRIDOR',        90),
        (5, 1, 'CORRIDOR_TURN',    0),

        # Linha Sul da Arena + Beco DeadEnd
        (0, 0, 'CORNER_SQ',      180),
        (1, 0, 'EDGE',           270),
        (2, 0, 'EDGE',           270),
        (3, 0, 'CORNER_ROUND',   270),
        (5, 0, 'DEAD_END',       180),
    ]

    # Abertura Norte do corredor (não tapar com Tile_00_Paredao_Cheio na frente da porta!)
    open_portals = {(1, 4), (2, 4), (1, 5), (2, 5)}

    origin_x = 0.0
    origin_y = -40.0

    occupied = set()
    for idx, (gx, gy, key, rot_deg) in enumerate(layout):
        occupied.add((gx, gy))
        src = tiles[key]
        inst = bpy.data.objects.new(f"Prev_{idx:02d}_{src.name}", src.data)
        inst.location = (origin_x + gx * TILE_SIZE, origin_y + gy * TILE_SIZE, 0.0)
        inst.rotation_euler = (0.0, 0.0, math.radians(rot_deg))
        preview_col.objects.link(inst)

    # Gera automaticamente os anéis anti-void de Tile_00_Paredao_Cheio sem sobrepor nada!
    antivoid_cells = set()
    for gx, gy in occupied:
        for dx in range(-PREVIEW_ANTIVOID_RINGS, PREVIEW_ANTIVOID_RINGS + 1):
            for dy in range(-PREVIEW_ANTIVOID_RINGS, PREVIEW_ANTIVOID_RINGS + 1):
                c = (gx + dx, gy + dy)
                if c not in occupied and c not in open_portals:
                    antivoid_cells.add(c)

    solid_src = tiles['SOLID_WALL']
    for idx, (gx, gy) in enumerate(sorted(antivoid_cells)):
        inst = bpy.data.objects.new(f"AntiVoid_{idx:02d}_{gx}_{gy}", solid_src.data)
        inst.location = (origin_x + gx * TILE_SIZE, origin_y + gy * TILE_SIZE, 0.0)
        antivoid_col.objects.link(inst)

    create_astronaut_scale_ref(
        ref_mat, preview_col,
        location=(origin_x + 1.5 * TILE_SIZE, origin_y + 1.0 * TILE_SIZE, 0.0)
    )


def export_tiles_to_fbx(tiles_list, output_dir):
    os.makedirs(output_dir, exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')

    for obj in tiles_list:
        saved_loc = obj.location.copy()
        saved_rot = obj.rotation_euler.copy()

        obj.location = (0.0, 0.0, 0.0)
        obj.rotation_euler = (0.0, 0.0, 0.0)
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj

        fbx_path = os.path.join(output_dir, f"{obj.name}.fbx")
        bpy.ops.export_scene.fbx(
            filepath=fbx_path,
            use_selection=True,
            object_types={'MESH'},
            apply_scale_options='FBX_SCALE_ALL',
            axis_forward='-Z',
            axis_up='Y',
            use_mesh_modifiers=True,
            mesh_smooth_type='FACE',
            bake_anim=False,
        )

        obj.select_set(False)
        obj.location = saved_loc
        obj.rotation_euler = saved_rot

    print(f"[Plerotus Kit 6x6] {len(tiles_list)} arquivos FBX exportados em: {output_dir}")


# ------------------------------------------------------------------------------
# EXECUÇÃO PRINCIPAL
# ------------------------------------------------------------------------------
def main():
    guide_col    = get_or_recreate_collection("00_Guias_Conexao")
    base_col     = get_or_recreate_collection("01_Blocos_Base_6x6")
    prev_col     = get_or_recreate_collection("02_Preview_Sala_Exemplo")
    antivoid_col = get_or_recreate_collection("02B_Preview_AntiVoid")
    materials, mat_seta, mat_limite, ref_mat = create_materials()

    # Espaçamento compacto de 8m (agora todos os blocos têm exatamente 6m x 6m!)
    gap = TILE_SIZE + 2.0  # 8m
    row_top = 8.0
    row_bot = 0.0

    tiles = {
        # Fileira 1: Anti-Void + Blocos de Sala/Arena
        'SOLID_WALL': build_grid_tile(
            "Tile_00_Paredao_Cheio", 'SOLID_WALL', materials, base_col, (0 * gap, row_top, 0.0)
        ),
        'CENTER': build_grid_tile(
            "Tile_01_Centro_Plano", 'CENTER', materials, base_col, (1 * gap, row_top, 0.0)
        ),
        'EDGE': build_grid_tile(
            "Tile_02_Borda_Reta", 'EDGE', materials, base_col, (2 * gap, row_top, 0.0)
        ),
        'CORNER_SQ': build_grid_tile(
            "Tile_03_Canto_Quadrado", 'CORNER_SQ', materials, base_col, (3 * gap, row_top, 0.0)
        ),
        'CORNER_ROUND': build_circular_corner_tile(
            "Tile_04_Canto_Circular", materials, base_col, (4 * gap, row_top, 0.0)
        ),
        'DIAGONAL': build_grid_tile(
            "Tile_05_Diagonal", 'DIAGONAL', materials, base_col, (5 * gap, row_top, 0.0)
        ),

        # Fileira 2: Transições, Corredores 6m, Curva e DeadEnd
        'INNER_CORNER': build_grid_tile(
            "Tile_06_Canto_Interno", 'INNER_CORNER', materials, base_col, (0 * gap, row_bot, 0.0)
        ),
        'CORRIDOR_MOUTH': build_grid_tile(
            "Tile_06B_Boca_Corredor", 'CORRIDOR_MOUTH', materials, base_col, (1 * gap, row_bot, 0.0)
        ),
        'CORRIDOR': build_grid_tile(
            "Tile_07_Corredor", 'CORRIDOR', materials, base_col, (2 * gap, row_bot, 0.0)
        ),
        'DEAD_END': build_grid_tile(
            "Tile_08_Beco_DeadEnd", 'DEAD_END', materials, base_col, (3 * gap, row_bot, 0.0)
        ),
        'CORRIDOR_TURN': build_grid_tile(
            "Tile_09_Curva_Corredor", 'CORRIDOR_TURN', materials, base_col, (4 * gap, row_bot, 0.0)
        ),
        'CONCAVE_CORNER': build_grid_tile(
            "Tile_10_Canto_Concavo", 'CONCAVE_CORNER', materials, base_col, (5 * gap, row_bot, 0.0)
        ),
    }

    # Guias visuais de conexão (não exportadas no FBX)
    create_connection_guide_for_tile(tiles['SOLID_WALL'],     (),                   'SOLID_WALL',     mat_seta, mat_limite, guide_col)
    create_connection_guide_for_tile(tiles['CENTER'],         ('N', 'S', 'E', 'W'), 'CENTER',         mat_seta, mat_limite, guide_col)
    create_connection_guide_for_tile(tiles['EDGE'],           ('N', 'S', 'W'),      'EDGE',           mat_seta, mat_limite, guide_col)
    create_connection_guide_for_tile(tiles['CORNER_SQ'],      ('S', 'W'),           'CORNER_SQ',      mat_seta, mat_limite, guide_col)
    create_connection_guide_for_tile(tiles['CORNER_ROUND'],   ('S', 'W'),           'CORNER_ROUND',   mat_seta, mat_limite, guide_col)
    create_connection_guide_for_tile(tiles['DIAGONAL'],       ('S', 'W'),           'DIAGONAL',       mat_seta, mat_limite, guide_col)
    create_connection_guide_for_tile(tiles['INNER_CORNER'],   ('N', 'S', 'E', 'W'), 'INNER_CORNER',   mat_seta, mat_limite, guide_col)
    create_connection_guide_for_tile(tiles['CORRIDOR_MOUTH'], ('N', 'S', 'E', 'W'), 'CORRIDOR_MOUTH', mat_seta, mat_limite, guide_col)
    create_connection_guide_for_tile(tiles['CORRIDOR'],       ('N', 'S'),           'CORRIDOR',       mat_seta, mat_limite, guide_col)
    create_connection_guide_for_tile(tiles['DEAD_END'],       ('S',),               'DEAD_END',       mat_seta, mat_limite, guide_col)
    create_connection_guide_for_tile(tiles['CORRIDOR_TURN'],  ('S', 'W'),           'CORRIDOR_TURN',  mat_seta, mat_limite, guide_col)
    create_connection_guide_for_tile(tiles['CONCAVE_CORNER'], ('S', 'W'),           'CONCAVE_CORNER', mat_seta, mat_limite, guide_col)

    build_preview_room(tiles, ref_mat, prev_col, antivoid_col)

    if EXPORTAR_FBX:
        export_tiles_to_fbx(list(tiles.values()), PASTA_EXPORT_FBX)

    print("=================================================================")
    print("[Plerotus Kit 6x6 v4] Gerado com sucesso — ZERO sobreposição!")
    print(f"  • 11 blocos exatos 6m x 6m em '01_Blocos_Base_6x6' (incluindo Tile_00_Paredao_Cheio)")
    print(f"  • Sala preview + {PREVIEW_ANTIVOID_RINGS} anéis anti-void ({PREVIEW_ANTIVOID_RINGS * int(TILE_SIZE)}m) sem Z-fighting")
    print("  • Mude EXPORTAR_FBX = True p/ exportar os 11 .fbx limpos pra Unity!")
    print("=================================================================")


if __name__ == "__main__":
    main()
