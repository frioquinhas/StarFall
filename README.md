# STARFALL

Jogo 3D de piratas espaciais no browser: universo procedural determinístico, naves-galeão com cascos de madeira e velas solares, voo newtoniano.

## Protótipo atual (v0.1)

- Um sistema estelar gerado a partir de uma seed (a mesma seed gera sempre o mesmo sistema): estrela, 4 a 7 planetas de 8 tipos, anéis, luas, nuvens, atmosferas, cinturão de asteroides instanciado e nebulosa pintada.
- Nave pirata original pilotável, com assistência de voo, voo newtoniano puro, pós-combustão e cruzeiro solar.
- HUD com velocidade, impulso, marcadores de planetas, vetor de velocidade, carta do sistema e ficha do alvo com lore gerada.

## Correr

É um único `index.html` sem build. Abre com qualquer servidor estático, por exemplo:

```
npx serve .
```

A seed vai no endereço: `index.html#tortuga-7`. Para forçar WebGL: `#webgl`.

## Tecnologia

- [Three.js](https://threejs.org) r187 (licença MIT, grátis), carregado de jsDelivr.
- `WebGPURenderer`: usa WebGPU quando o browser suporta e passa sozinho para WebGL 2 quando não.
- Pós-processamento em TSL: bloom, vinheta e gradação de cor quente.

## Controlos

| Tecla | Ação |
|---|---|
| Rato / setas | picar e guinar |
| W / S | impulso frente / trás |
| A / D | deslizar lateral |
| R / F | subir / descer |
| Q / E | rolar |
| Shift | pós-combustão |
| J | cruzeiro solar |
| X | assistência de voo |
| T | próximo alvo |
| C | câmara |
| M / H | carta / ajuda |
