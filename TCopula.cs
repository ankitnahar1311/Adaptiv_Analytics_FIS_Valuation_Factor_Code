using System;
using System.Collections.Generic;
using System.ComponentModel;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// The copula of the multivariate t distribution.
    /// </summary>
    [Serializable, System.ComponentModel.DisplayName("t-Copula")]
    public class TCopula : CopulaModel
    {
        private double fDegrees = 6.0;
        private double[,] fTransforms;

        /// <summary>
        /// Default constructor.
        /// </summary>
        public TCopula()
        {
            Persistence_Period = new Period(1.0);
        }

        /// <summary>
        /// The number of degrees of freedom in the t distribution.
        /// </summary>
        [Description("Number of degrees of freedom in the t distribution.")]
        public double Degrees_Of_Freedom
        {
            get
            {
                return fDegrees;
            }
            
            set
            {
                fDegrees = value > 0 ? value : fDegrees;
            }
        }

        /// <summary>
        /// The period of persistance of a given random copula on a scenario path. Zero
        /// means infinite persistance.
        /// </summary>
        public Period Persistence_Period
        {
            get; set;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (TCopula)to;
            obj.Degrees_Of_Freedom = Degrees_Of_Freedom;
            obj.Persistence_Period = Persistence_Period;
            if (fTransforms == null)
                obj.fTransforms = null;
            else
                obj.fTransforms = (double[,])fTransforms.Clone();
        }

        /// <summary>
        /// Return true iff this copula supports conditioning monte carlo.
        /// </summary>
        public override bool SupportsConditioning()
        {
            return false;
        }

        /// <summary>
        /// Initialization that should be performed before the copula is cloned.
        /// </summary>
        public override void PreCloneInititialize(RiskFactorList factors, int numScenarios, int seedIn, out int seedOut)
        {
            seedOut = seedIn;
            int[] seeds = CalcUtils.GenerateRandomIntegers(seedIn, 1, out seedOut);
            using (var randomCache = Vector.Cache(numScenarios))
            {
                RandomVector randomVector = new RandomVector(numScenarios, RandomType.Uniform, seeds[0], VectorAllocation.AllocateFromCache(randomCache));
                int numPeriods = Persistence_Period == 0
                                     ? 1
                                     : GetRolloverPeriod(CalcUtils.DaysToYears(factors.fEndDate - factors.fBaseDate)) + 1;

                fTransforms = new double[numPeriods, numScenarios];
                for (int period = 0; period < numPeriods; ++period)
                {
                    randomVector.Next(0);
                    for (int scenario = 0; scenario < numScenarios; ++scenario)
                        fTransforms[period, scenario] = Math.Sqrt(fDegrees / CalcUtils.Chi2_inv(randomVector.Values[scenario], fDegrees));
                }
            }
        }

        /// <summary>
        /// Apply the copula to the given vector of independent standard normal draws to create a draw from the joint distribution.
        /// </summary>
        /// <param name="normals">The vector of independent standard normal draws which will be modified by this method.></param>
        /// <param name="factors">The risk factor list associated with this joint distribution.</param>
        /// <param name="t">The simulation time.</param>
        /// <param name="absoluteScenario">The absolute index of the scenario of this invokation.</param>
        /// <param name="correlations">The correlation matrix for the given standard normal draws.</param>
        /// <param name="projection">The list of indexes of the standard normal draws within the given correlation matrix.</param>
        public override void Apply(Vector normals, RiskFactorList factors, double t, int absoluteScenario, Matrix correlations, IList<int> projection)
        {
            correlations.ActOn(normals, projection);

            int period = GetRolloverPeriod(t);
            for (int i = 0; i < normals.Count; i++)
                normals[i] = CalcUtils.N_inv(CalcUtils.T(normals[i] * fTransforms[period, absoluteScenario], fDegrees));
        }

        /// <inheritdoc />
        public override string[] GetPointIDs()
        {
            return new string[] { "t-Transform" };
        }

        /// <inheritdoc />
        public override Vector[] PointValues(Func<Vector> alloc, double t)
        {
            Vector v = alloc();
            int period = GetRolloverPeriod(t);
            int offset = fParent.fStartElement;
            int count = fParent.NumScenarios;
            for (int i = 0; i < count; ++i)
                v[i] = fTransforms[period, i + offset];

            v.PostLoop();
            return new[] { v };
        }

        /// <summary>
        /// Return the rollover period for the givin simulation time.
        /// </summary>
        private int GetRolloverPeriod(double t)
        {
            return Persistence_Period < CalcUtils.DAY_IN_YEARS ? 0 : (int)Math.Floor(t / Persistence_Period);
        }
    }
}