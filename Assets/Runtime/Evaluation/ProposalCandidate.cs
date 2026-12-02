using System;
using MixedInitiativePCG.Algorithms;
using MixedInitiativePCG.Data;

namespace MixedInitiativePCG.Evaluation
{
    /// <summary>
    /// Representa una propuesta generada por el sistema (WFC o Markov), evaluada mediante heurísticas
    /// y comparada frente al mapa actual antes de que el diseñador decida aceptarla o rechazarla.
    /// </summary>
    [Serializable]
    public class ProposalCandidate
    {
        public int rank;
        public AlgorithmType algorithm;
        public int seed;
        public MapGrid grid;
        public HeuristicReport evaluation;
        public float deltaTotalScore;
        public float deltaPlayability;
        public float deltaVerticality;
        public float deltaBalance;
        public int modifiedCellsCount;
        public string notes;
    }
}
