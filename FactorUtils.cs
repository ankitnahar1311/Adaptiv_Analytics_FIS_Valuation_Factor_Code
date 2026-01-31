using System;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Risk Factor utility methods
    /// </summary>
    public static class FactorUtils
    {
        private static readonly Func<FactorID, int, FactorID> fSimpleFactiorIdCreator;

        static FactorUtils()
        {
            fSimpleFactiorIdCreator = (factorId, i) => factorId;
        }

        /// <summary>
        /// Register Risk Factor Process
        /// </summary>
        /// <typeparam name="T">The type of the factor being registered.</typeparam>
        public static T CreateProcess<T>(string id, int i, RiskFactorList riskFactors, Func<FactorID, int, FactorID> correlatedNormalsIdCreator) where T : RiskFactor
        {
            var factorId = CreateProcessFactorID(id, i);
            var correlatedNormalsId = correlatedNormalsIdCreator(factorId, i);
            return riskFactors.Register<T>(factorId, correlatedNormalsId);
        }

        /// <summary>
        /// Create method which generates a correlated normals factor id, based on the value of the correlatedNormalsId argument.
        /// </summary>
        public static Func<FactorID, int, FactorID> CreateCorrelatedNormalsIdCreator(string correlatedNormalsId)
        {
            if (string.IsNullOrWhiteSpace(correlatedNormalsId))
                return fSimpleFactiorIdCreator;

            return (factorId, i) => CreateProcessFactorID(correlatedNormalsId, i);
        }

        /// <summary>
        /// Create FactorID for Risk Factor Process.
        /// </summary>
        private static FactorID CreateProcessFactorID(string id, int i)
        {
            return new FactorID(id + FactorID.CodeSeparator + "PC" + Convert.ToString(i + 1));
        }
    }
}
