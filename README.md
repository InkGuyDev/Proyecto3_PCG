# Generación Procedural con Iniciativa Mixta — Plataformas 2D (Unity Tilemap)

Herramienta integrada en el **Editor de Unity** para el diseño colaborativo (Iniciativa Mixta) de niveles de **plataformas 2D**, combinando **Wave Function Collapse (WFC)**, **Cadenas de Markov 2D**, edición manual en Scene View, protección de zonas, regeneración parcial persistente y optimización guiada por heurísticas.

## Integrantes
- *(Agregar nombres del equipo)*

---

## 1. Dominio y Representación

El dominio seleccionado es el diseño de **niveles de videojuegos de plataformas 2D** renderizados mediante **Unity 2D Tilemap (`TileBase`)**.

### Representación compartida (`MapGrid`)
Ambos algoritmos (WFC y Cadenas de Markov), el editor manual y el evaluador heurístico operan sobre una misma matriz 2D discreta (`MapGrid`) con coordenadas `(x, y)` alineadas al `Tilemap` de Unity (`x` de izquierda a derecha, `y` de abajo hacia arriba), acompañada de dos máscaras booleanas persistentes:
- `protectedMask`: marca las celdas fijadas/protegidas por el diseñador.
- `selectedMask`: marca la subregión autorizada para regeneración parcial.

| ID | Símbolo | Elemento | Categoría Semántica | Rol en el juego |
| :-: | :-: | :--- | :--- | :--- |
| `0` | `.` | Aire | `Air` | Espacio transitable libre. |
| `1` | `#` | Suelo | `Solid` | Terreno sólido base y muros infranqueables. |
| `2` | `=` | Plataforma | `Platform` | Plataforma elevada atravesable desde abajo. |
| `3` | `^` | Pinchos | `Hazard` | Obstáculo peligroso para el jugador. |
| `4` | `o` | Moneda | `Collectible` | Recompensa / punto de interés. |
| `5` | `B` | Bloque | `Solid` | Columna o estructura sólida vertical. |

Los recursos visuales (`TileBase`) y las matrices de entrenamiento (`TrainingMapAsset`, con soporte ASCII y CSV/.txt) se configuran mediante `ScriptableObject`, permitiendo intercambiar estilos visuales (por ejemplo, `Palette_Pradera` vs. `Palette_Caverna`) o ejemplos de entrenamiento sin modificar código fuente.

### Representación alternativa (análisis de diseño)
Una representación alternativa viable para plataformas 2D es un **grafo de patrones/segmentos (chunks) o grafo de plataformas** (nodos con posición, ancho y tipo de plataforma conectados por aristas de salto alcanzable). Esa representación facilita garantizar la jugabilidad de forma constructiva, pero reduce la granularidad de edición celda a celda; por ello se optó por una matriz de tiles con verificación BFS.

---

## 2. Técnicas de PCG Implementadas

### Wave Function Collapse (`WFCModel` + `WFCGenerator`)
- **Entrenamiento**: extrae reglas de adyacencia en las 4 direcciones cardinales (Norte, Este, Sur, Oeste), frecuencias de aparición y tiles válidos en los bordes del mapa desde los `TrainingMapAsset`.
- **Generación**: aplica selección por **mínima entropía de Shannon**, colapso ponderado por frecuencia y propagación AC-3 por cola.
- **Iniciativa mixta**: antes de colapsar, propaga las restricciones desde las celdas protegidas y el perímetro fijo hacia el interior de la región editable.
- **Manejo de contradicciones**: usa **backtracking cronológico acotado** (pila de snapshots de dominio) combinado con **reinicios controlados**. Si las restricciones del usuario impiden hallar solución, se informa la celda exacta en conflicto en la interfaz y en la Scene View sin sobrescribir jamás las celdas protegidas.

### Cadenas de Markov 2D (`MarkovModel` + `MarkovGenerator`)
- **Orden de generación**: por columnas de izquierda a derecha y de abajo hacia arriba (`LeftToRight_BottomToTop`), coherente con el progreso horizontal y la gravedad de un juego de plataformas 2D (también configurable a arriba-hacia-abajo).
- **Contexto y bordes**: aprende probabilidades condicionales $P(t \mid \text{Oeste}, \text{Sur})$ con tokens explícitos de borde (`BORDER_WEST`, `BORDER_SOUTH`, `BORDER_EAST`, `BORDER_NORTH`) y **backoff jerárquico** (2D $\rightarrow$ 1D Oeste/Sur $\rightarrow$ Unigrama con suavizado de Laplace).
- **Integración con regeneración parcial**: al regenerar una subregión rodeada de celdas fijas, pondera las probabilidades candidatas mediante condicionamiento hacia adelante $P(\text{Este} \mid t)$ y $P(\text{Norte} \mid t)$ para suavizar las costuras y respeta estrictamente las celdas protegidas.

---

## 3. Heurísticas y Optimización Efectiva

El sistema evalúa cada mapa mediante tres heurísticas cuantificables normalizadas en $[0, 1]$, combinadas por suma ponderada configurable:

1. **H1 — Jugabilidad y Accesibilidad (`playabilityScore`)**: ejecuta una búsqueda en anchura (**BFS**) con cinemática de salto/caída desde la zona inicial izquierda para medir el avance horizontal alcanzable (65%) y la proporción de plataformas pisables accesibles (35%).
2. **H2 — Desafío y Verticalidad (`verticalityChallengeScore`)**: evalúa la variedad de alturas y niveles de plataformas (evitando mapas planos) junto con una densidad saludable de peligros y penalizaciones por peligros flotantes o injustos en el inicio.
3. **H3 — Balance de Terreno y Recompensas (`balanceRewardScore`)**: mide el equilibrio aire/terreno y la proporción de monedas colocadas en posiciones realmente alcanzables desde el recorrido del jugador.

Al presionar **Proponer y Optimizar**, la herramienta genera $N$ alternativas sobre el mapa o región seleccionada, las evalúa, las ordena por puntaje y muestra la tabla comparativa **Antes vs. Después ($\Delta$)** para que el diseñador previsualice las mejores opciones en el Tilemap y decida **Aceptar** o **Rechazar**.

---

## 4. Instalación y Uso en Unity

1. Abrir o crear un proyecto **2D (URP o Built-in)** en Unity (2022.3 LTS o Unity 6) con el módulo estándar **2D Tilemap** habilitado.
2. Copiar la carpeta `MixedInitiativePCG/` dentro de `Assets/`.
3. En la barra superior de Unity, ir a:
   `Tools -> Mixed-Initiative PCG -> Crear Escena y Assets de Ejemplo (1 Clic)`
4. Esto crea automáticamente la escena con `Grid` + `Tilemap`, las paletas `Palette_Pradera` y `Palette_Caverna`, los mapas de entrenamiento y abre la ventana **Mixed-Initiative PCG**.
5. Flujo recomendado de co-creación:
   - Generar un mapa inicial con **WFC** o **Markov**.
   - Usar **Pintar Tile** en la Scene View para editar manualmente (las celdas editadas quedan protegidas en rojo automáticamente).
   - Usar **Región (Rect)** para seleccionar una zona en cian y elegir **Solo Región Seleccionada (Parcial)**.
   - Presionar **Proponer y Optimizar** con WFC o Markov, comparar las métricas **Antes vs. Después** y hacer clic en **Aceptar** o **Rechazar**.
   - Para cambiar recursos visuales o matrices sin tocar código: arrastrar `Palette_Caverna` al campo **Paleta de Tiles** o reemplazar el asset en **Mapas de Entrenamiento** y presionar **Entrenar Modelos**.

---

## 5. Capturas Comparativas del Proceso de Refinamiento
*(Agregar aquí las capturas de su demostración antes de entregar)*
- `docs/01_mapa_inicial_wfc.png` — Mapa inicial generado con WFC.
- `docs/02_edicion_manual_y_proteccion.png` — Edición manual y selección de región parcial.
- `docs/03_comparativa_heuristica_markov.png` — Propuesta optimizada con tabla Antes vs. Después.
- `docs/04_cambio_paleta_y_entrenamiento.png` — Cambio de paleta visual (`Palette_Caverna`) sin modificar scripts.
