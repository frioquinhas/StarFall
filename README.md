# STARFALL

Jogo de piratas espaciais em mundo aberto, multijogador, feito em **Unity 6 com HDRP**. Universo gerado a partir de uma seed, naves-galeão com cascos de madeira e velas solares, e jogabilidade à GTA: andas a pé, saltas para o convés de outra nave, pegas no leme e partes com ela.

O visual segue o estilo de aventura pintada (luz quente, nebulosas douradas e roxas, navios à vela no espaço), sempre com designs originais.

## O que já funciona (v0.2, base em Unity)

- **Universo por seed**: estrela, 4 a 7 planetas de 8 tipos com texturas procedurais, nuvens, atmosferas com brilho no limbo, anéis, luas, cinturão de asteroides instanciado e um céu de nebulosa pintado num cubemap HDR. A mesma seed gera sempre o mesmo sistema.
- **Naves procedurais**: chalupa, corveta, galeão mercante e fragata da Coroa, com pintura por facção.
- **Voo newtoniano** com assistência de voo, pós-combustão e cruzeiro solar para longas distâncias.
- **Pirata a pé, na terceira pessoa**: anda e salta no convés (mesmo com a nave a voar), salta borda fora para o espaço, usa o jetpack, aterra no convés de outra nave e caminha em planetas.
- **Entrar e sair de qualquer nave**: chega ao leme, carrega em **F**, e a nave é tua. Há naves livres atracadas junto ao planeta inicial.
- **Multijogador**: jogar a solo, criar servidor no teu PC, entrar por IP, ou servidor dedicado sem gráficos.
- **Pós-processamento pintado**: bloom, ACES, tons divididos (sombras violeta, luzes douradas), vinheta.

## Como abrir

1. Instala o [Unity Hub](https://unity.com/download) e, a partir dele, o **Unity 6.3 LTS** (licença Personal, grátis). Inclui o módulo **Windows Build Support**.
2. No Unity Hub: **Add > Add project from disk** e escolhe esta pasta.
3. Na primeira abertura o projeto instala sozinho os pacotes (HDRP, Netcode for GameObjects, Unity Transport). Espera que acabe de compilar.
4. Depois corre sozinho o menu **Starfall > Preparar projeto** (cria materiais, prefabs de rede e a cena). Se algo aparecer cor-de-rosa, abre **Window > Rendering > HDRP Wizard** e carrega em **Fix All**.
5. Abre a cena `Assets/Starfall/Scenes/Starfall.unity` e carrega em **Play**.

## Controlos

| A pé | |
|---|---|
| WASD | andar |
| Shift | correr |
| Espaço | saltar |
| Rato | olhar · roda afasta a câmara |
| F | pegar no leme da nave mais próxima |
| Fora do convés | jetpack: WASD, Espaço sobe, Ctrl desce |

| Ao leme | |
|---|---|
| W / S | impulso frente / trás |
| A / D | deslizar lateral |
| Espaço / Ctrl | subir / descer |
| Rato ou setas | picar e guinar |
| Q / E | rolar |
| Shift | pós-combustão |
| J | cruzeiro solar |
| X | assistência de voo |
| F | largar o leme |

H mostra a ajuda, Esc pausa.

## Multijogador

- **Criar servidor**: o teu PC é o servidor e também jogas. Os amigos entram com o teu IP (porta UDP 7777 aberta no router).
- **Entrar num servidor**: escreve o IP (`1.2.3.4` ou `1.2.3.4:7777`).
- **Servidor dedicado** (build Windows ou Linux): `Starfall.exe -batchmode -nographics -server -seed tortuga -port 7777`.

Cada nave é controlada por quem está ao leme; quando ninguém está, o servidor mantém-na parada. Cada pirata é simulado pelo próprio jogador e interpolado nos outros.

## Tecnologia

- Unity 6.3 LTS, HDRP 17 (só PC).
- Netcode for GameObjects + Unity Transport (grátis).
- Todo o conteúdo é gerado em código (`Assets/Starfall/Runtime`): geradores determinísticos com uma sub-seed por subsistema (`Rng.Stream(seed, tag)`), para que acrescentar um gerador novo não mude os antigos.

## Estrutura

```
Assets/Starfall/
  Runtime/Core       Rng e ruído determinísticos
  Runtime/Gen        sistema estelar, texturas e malhas procedurais
  Runtime/World      construção do universo, luz e pós-processamento
  Runtime/Ship       construtor de naves e convés
  Runtime/Net        pirata, nave e seed em rede
  Runtime/UI         HUD, menus, câmara e modelo do pirata
  Editor             preparação automática do projeto
web-prototype/       primeiro protótipo em Three.js (referência)
```

## Limitações conhecidas desta versão

- Os planetas estão parados nas órbitas (ainda sem referenciais em movimento) e a superfície é uma esfera lisa, sem relevo.
- Sem colisões com o exterior dos cascos; o convés é uma superfície caminhável.
- Ainda sem combate, abordagem com arpão, facções e missões (próximas fases do documento de design).
