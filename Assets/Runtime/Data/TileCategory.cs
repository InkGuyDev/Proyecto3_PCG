using System;

namespace MixedInitiativePCG.Data
{
    /// <summary>
    /// Categoría semántica de cada tile en el dominio de Plataformas 2D.
    /// Permite que las heurísticas funcionen independientemente de los sprites o paletas visuales.
    /// </summary>
    public enum TileCategory
    {
        Air = 0,
        Solid = 1,
        Platform = 2,
        Hazard = 3,
        Collectible = 4,
        Decoration = 5
    }

    public enum AlgorithmType
    {
        WFC = 0,
        Markov = 1
    }

    public enum MarkovTraversalOrder
    {
        LeftToRight_BottomToTop = 0,
        LeftToRight_TopToBottom = 1
    }
}
