using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Drift enum to determine drift in GaussianKeyRateInterestRateModel.
    /// </summary>
    public enum DriftMethod2
    {
        Drift_To_Forward, Historical, None
    }

    /// <summary>
    /// A representation of a key rate that has an assigned tenor.
    /// </summary>
    /// <remarks>Can be entered in either double or Term representation.</remarks>
    [Serializable]
    public class KeyRate : IStringConverter, IComparable, IEquatable<KeyRate>
    {
        private double fTenor;
        private bool fIsTerm;

        /// <summary>
        /// Constructor.
        /// </summary>
        public KeyRate()
        {
            fTenor  = 0.0;
            fIsTerm = true;
        }

        /// <summary>
        /// Constructor.
        /// </summary>
        public KeyRate(double tenor)
        {
            fTenor  = tenor;
            fIsTerm = true;
        }

        public string Tenor
        {
            get
            {
                if (fIsTerm)
                    return Period.ValueToTerm(fTenor).ToString();
                else
                    return fTenor.ToString();
            }

            set
            {
                if (CalcUtils.TryParsePoint(value, out fTenor))
                {
                    double dummy;
                    if (double.TryParse(value, out dummy))
                        fIsTerm = false;
                    else
                        fIsTerm = true;
                }
                else
                {
                    throw new AnalyticsException(value + " is not a valid number or term string.");
                }
            }
        }

        /// <summary>
        /// Implicit conversion.
        /// </summary>
        public static implicit operator double(KeyRate keyRate)
        {
            return keyRate.fTenor;
        }

        /// <summary>
        /// Implicit conversion.
        /// </summary>
        public static implicit operator KeyRate(double value)
        {
            return new KeyRate(value);
        }

        /// <summary>
        /// Implicit conversion.
        /// </summary>
        public static implicit operator string(KeyRate keyRate)
        {
            return Period.ValueToTerm(keyRate).ToString();
        }

        /// <summary>
        /// Return string representation.
        /// </summary>
        public override string ToString()
        {
            return Tenor;
        }

        /// <summary>
        /// Construct from string representation.
        /// </summary>
        public void FromString(string value)
        {
            Tenor = value;
        }

        /// <summary>
        /// IComparable method.
        /// </summary>
        /// <remarks>Needed to sort the list.</remarks>
        public int CompareTo(object obj)
        {
            if (obj == null)
                return 1;

            var keyRate = obj as KeyRate;
            if (keyRate != null)
                return ((double)this).CompareTo(keyRate);
            else
                throw new AnalyticsException("Object is not a Key Rate");
        }

        /// <summary>
        /// IEqualityComparer method.
        /// </summary>
        /// <remarks>Needed to remove duplicate entries.</remarks>
        public bool Equals(KeyRate obj)
        {
            return (double)obj == (double)this;
        }

        /// <summary>
        /// IEqualityComparer method.
        /// </summary>
        /// <remarks>Needed to remove duplicate entries.</remarks>
        public override int GetHashCode()
        {
            return ((double)this).GetHashCode();
        }

        /// <summary>
        /// Returns true of obj is a KeyRate with the same tenor.
        /// </summary>
        /// <remarks>Needed to remove duplicate entries.</remarks>
        public override bool Equals(object obj)
        {
            KeyRate keyRate = obj as KeyRate;
            if (keyRate == null)
                return false;
            else
                return Equals(keyRate);
        }
    }

    /// <summary>
    /// Interest rate model driven by multiple key rate risk factors
    /// each driven by a brownian motion.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Gaussian Key Rates Interest Rate Model")]
    public class GaussianKeyRatesInterestRateModel : InterestRateModel, ICorrelatedNormalCoefficients
    {
        [NonSerialized]
        protected List<InterestWienerProcess> fProcesses = null;
        [NonSerialized]
        protected List<KeyRate> fNonZeroRiskFactorTenors = null;

        private RateCurve fVol = new RateCurve();
        private RateCurve fDrift = new RateCurve();
        private RateVectorCurve fTwoPointSimulatedRateVectorCurve = null;
        private DisplayableList<KeyRate> fRiskFactorTenors = new DisplayableList<KeyRate>();

        public ProbabilityDistribution Distribution_Type
        {
            get; set;
        }

        public DriftMethod2 Rate_Drift_Model
        {
            get; set;
        }

        public DisplayableList<KeyRate> Risk_Factor_Tenors
        {
            get { return fRiskFactorTenors; } set { SetRiskFactorTenors(value); }
        }

        public RateCurve Drift
        {
            get { return fDrift; } set { fDrift.Assign(value); }
        }

        public RateCurve Vol
        {
            get { return fVol; } set { fVol.Assign(value); }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (GaussianKeyRatesInterestRateModel)to;

            // Properties
            obj.Distribution_Type = this.Distribution_Type;
            obj.Rate_Drift_Model = this.Rate_Drift_Model;
            obj.Risk_Factor_Tenors = this.Risk_Factor_Tenors;
            obj.Drift = this.Drift;
            obj.Vol = this.Vol;

            // Fields
            obj.fTwoPointSimulatedRateVectorCurve = this.fTwoPointSimulatedRateVectorCurve;
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            fRiskFactorTenors = new DisplayableList<KeyRate>(fRiskFactorTenors.Distinct());
            fRiskFactorTenors.Sort();

            int n = fRiskFactorTenors.Count;
            fProcesses = new List<InterestWienerProcess>(n);
            fNonZeroRiskFactorTenors = new List<KeyRate>(n);

            for (int i = 0; i < n; i++)
            {
                if (fRiskFactorTenors[i] != 0.0)
                {
                    fNonZeroRiskFactorTenors.Add(fRiskFactorTenors[i]);
                    InterestWienerProcess process;
                    process = riskFactors.Register<InterestWienerProcess>(new string[] { fID.ToString(), fRiskFactorTenors[i] });
                    fProcesses.Add(process);
                }
            }
        }

        /// <summary>
        /// Clear any caches and prepare for calculation.
        /// </summary>
        public override void Prepare(PriceFactorList factors)
        {
            base.Prepare(factors);
            fTwoPointSimulatedRateVectorCurve = new RateVectorCurve(factors.NumScenarios, VectorType.Double);
        }

        /// <summary>
        /// Validate the factor model parameters.
        /// </summary>
        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);
            if (Rate_Drift_Model == DriftMethod2.Historical && Drift.Count == 0)
                errors.Add(ErrorLevel.Error, string.Format("Rate_Drift_Model is set to 'Historical' but there is no entry in Drift for {0}", GetKey()));

            if (Rate_Drift_Model != DriftMethod2.Historical && Drift.Count != 0)
                errors.Add(ErrorLevel.Info, string.Format("Rate_Drift_Model is not set to 'Historical' so entry in Drift has been ignored for {0}", GetKey()));
        }

        /// <summary>
        /// Return discount factor at time t for time u.
        /// </summary>
        /// <remarks>Price factor cone cannot be calculated exactly as we cannot get stochastic quantiles between two linearly 
        /// interpolated BMs without knowing the correlation between these BMs. Instead, for the factor cone calculation, assume 
        /// all yield curve points follow a BM with parameters obtained using linear interpolation on the parameter curves.</remarks>
        public override void GetValue(Vector vout, double t, double u)
        {
            if (t <= 0.0)
            {
                var curve = fPriceFactor.GetVectorCurve();
                vout.Assign(VectorMath.Exp(-curve[u] * u));
                return;
            }
            else if (t >= u)
            {
                vout.Assign(1.0);
                return;
            }

            // Calculate the parameters for the given horizon
            double tenor = Math.Max(CalcUtils.MinTime, u - t);

            if (fProcesses.Count == 0) // no risk factors => deterministic yield curve
            {
                var curve = fPriceFactor.GetVectorCurve();
                if (Rate_Drift_Model == DriftMethod2.Drift_To_Forward) // use forward rate.
                    vout.Assign((curve[u] * u - curve[t] * t) / tenor);
                else
                {
                    // use initial rate + any drift.
                    vout.Assign(curve[tenor]);
                    if (Rate_Drift_Model == DriftMethod2.Historical)
                        AddDriftTermToRate(vout, Drift[tenor] * t);
                }
            }
            else
            {
                int lowerTenorIndex = Math.Max(0, LocationExtensions.Locate<KeyRate>(fNonZeroRiskFactorTenors, tenor));
                if (lowerTenorIndex + 1 < fNonZeroRiskFactorTenors.Count && fNonZeroRiskFactorTenors[lowerTenorIndex + 1] == tenor)
                    ++lowerTenorIndex;
                bool isOneRiskFactor = fNonZeroRiskFactorTenors[lowerTenorIndex] == tenor || fNonZeroRiskFactorTenors.Count == lowerTenorIndex + 1 || tenor < fNonZeroRiskFactorTenors[0];

                fTwoPointSimulatedRateVectorCurve.Clear();
                EvolveKeyRateAndAddToCurve(vout, lowerTenorIndex, t);
                if (!isOneRiskFactor)
                    EvolveKeyRateAndAddToCurve(vout, lowerTenorIndex + 1, t);

                vout.Assign(fTwoPointSimulatedRateVectorCurve[tenor]);
            }

            vout.Assign(VectorMath.Exp(vout * (t - u)));
        }

        /// <summary>
        /// Use the default deflator.
        /// </summary>
        public override void GetDeflator(Vector vout, double t, double u)
        {
            TimeGridDeflation(vout, t, u, fProcesses[0].Path().X);
        }

        /// <summary>
        /// ICorrelatedNormalCoefficients implementation.
        /// For each correlated normal in modelCorrelatedNormals, adds a row to coefficientMatrix giving the
        /// coeeficients of that correlated normal with respect the factors in the statistics set.
        /// </summary>
        /// <remarks>All coefficeints / weights are automatically renormalised in CorrelationsCalibration.Calculate()</remarks>
        public virtual void CalculateCoefficients(IStatistics statistics, Type priceFactorType, RiskFactorList modelCorrelatedNormals, List<int> modelCorrelatedNormalIndexes, CoefficientMatrix coefficientMatrix)
        {
            if (modelCorrelatedNormalIndexes.Count != fRiskFactorTenors.Count)
                throw new CalibrationException(string.Format("Incorrect number of correlated normals for {0}.", GetKey()));

            // Get indexes of interest rates in statistics set
            List<int> indexes;
            List<double> points;
            StatisticsHelper.FindEntries(statistics, priceFactorType.Name, fID, out indexes, out points);
            if (indexes.Count == 0)
                return;

            SortIndexesRiskFactorsAndPoints(ref indexes, ref points);
            ReturnMethod returnMethod = Distribution_Type == ProbabilityDistribution.Lognormal ? ReturnMethod.Log : ReturnMethod.Diff;

            for (int i = 0; i < fRiskFactorTenors.Count; ++i)
            {
                if (coefficientMatrix.ContainsKey(modelCorrelatedNormalIndexes[i]))
                    continue; // Already have coefficient for this driver

                CoefficientRow row = new CoefficientRow(modelCorrelatedNormalIndexes[i]);
                coefficientMatrix[modelCorrelatedNormalIndexes[i]] = row;

                if (points[0] >= fRiskFactorTenors[i])
                    row[indexes[0]] = 1.0;
                else if (points[points.Count - 1] <= fRiskFactorTenors[i])
                    row[indexes[points.Count - 1]] = 1.0;
                else
                {
                    int lowerBoundIndex = Math.Max(0, LocationExtensions.Locate<double>(points, fRiskFactorTenors[i]));
                    if (fRiskFactorTenors[i] <= points[lowerBoundIndex + 1] + CalcUtils.TINY && fRiskFactorTenors[i] >= points[lowerBoundIndex + 1] - CalcUtils.TINY)
                        row[indexes[lowerBoundIndex + 1]] = 1.0;
                    else
                    {
                        double weightedLowerVol = StatisticsHelper.GetStatistic(statistics, indexes[lowerBoundIndex], BasePlugInStatisticsCalculations.VolatilityString, returnMethod);
                        double weightedUpperVol = StatisticsHelper.GetStatistic(statistics, indexes[lowerBoundIndex + 1], BasePlugInStatisticsCalculations.VolatilityString, returnMethod);
                        double lowerWeight = GetLowerWeight(points[lowerBoundIndex + 1], points[lowerBoundIndex], fRiskFactorTenors[i]);
                        weightedLowerVol *= lowerWeight;
                        weightedUpperVol *= 1.0 - lowerWeight;
                        row[indexes[lowerBoundIndex]] = weightedLowerVol;
                        row[indexes[lowerBoundIndex + 1]] = weightedUpperVol;
                    }
                }
            }
        }

        /// <summary>
        /// Accessor for KeyRate list.
        /// </summary>
        private void SetRiskFactorTenors(DisplayableList<KeyRate> source)
        {
            if (Object.ReferenceEquals(fRiskFactorTenors, source))
                return;

            fRiskFactorTenors.Clear();
            foreach (KeyRate sourceKeyRate in source)
            {
                var keyRate = new KeyRate(sourceKeyRate);
                fRiskFactorTenors.Add(keyRate);
            }
        }

        /// <summary>
        /// Adds drift to rate if model is Normal. Multiplies rate by exp(drift) if lognormal.
        /// </summary>
        private void AddDriftTermToRate(Vector rate, double drift)
        {
            if (Distribution_Type == ProbabilityDistribution.Lognormal)
                rate.MultiplyBy(Math.Exp(drift));
            else
                rate.Add(drift);
        }

        /// <summary>
        /// Adds stochastic term to rate if model is Normal. Multiplies rate by exp(-stochasticDrift + stochasticTerm) if lognormal.
        /// </summary>
        private void AddStochasticTermToRate(ref double rate, double stochasticTerm, double stochasticDrift)
        {
            if (Distribution_Type == ProbabilityDistribution.Lognormal)
                rate *= Math.Exp(-stochasticDrift + stochasticTerm);
            else
                rate += stochasticTerm;
        }

        /// <summary>
        /// Adds stochastic term to rate if model is Normal. Multiplies rate by exp(-stochasticDrift + stochasticTerm) if lognormal.
        /// </summary>
        private void AddStochasticTermToRate(Vector rate, Vector stochasticTerm, double stochasticDrift)
        {
            if (Distribution_Type == ProbabilityDistribution.Lognormal)
                rate.MultiplyBy(VectorMath.Exp(-stochasticDrift + stochasticTerm));
            else
                rate.Add(stochasticTerm);
        }

        /// <summary>
        /// Evolves the key rate risk factor and adds it to the rate curve.
        /// </summary>
        private void EvolveKeyRateAndAddToCurve(Vector vout, int index, double t)
        {
            double riskFactorTenor = fNonZeroRiskFactorTenors[index];
            double vol = Vol[riskFactorTenor];

            using (var cache = Vector.CacheLike(vout))
            {
                Vector mean = cache.Get();
                var curve = fPriceFactor.GetVectorCurve();

                if (Rate_Drift_Model == DriftMethod2.Drift_To_Forward)
                {
                    // Drift to implied forward rate
                    double tMaturity = t + riskFactorTenor;
                    mean.Assign((curve[tMaturity] * tMaturity - curve[t] * t) / riskFactorTenor);
                }
                else if (Rate_Drift_Model == DriftMethod2.Historical)
                {
                    // Drift to historical drift
                    mean.Assign(fPriceFactor.Curve[riskFactorTenor]);
                    AddDriftTermToRate( mean, Drift[riskFactorTenor] * t);
                }
                else
                    mean.Assign(fPriceFactor.Curve[riskFactorTenor]); // any stochastic drift is added later

                Vector stochasticTerm = cache.Get(vol * fProcesses[index].Path()[t]);
                Vector rateTenorPoint = cache.Get(mean);
                AddStochasticTermToRate(rateTenorPoint, stochasticTerm, 0.5 * vol * vol * t);
                fTwoPointSimulatedRateVectorCurve.SetValue(riskFactorTenor, rateTenorPoint);
            }
        }

        /// <summary>
        /// Gets the lower weight.
        /// </summary>
        /// <remarks>Lower weight is obtained by linearly interpolating between 
        /// 1.0 at the lowerBoundTenor and 0.0 at the upperBoundTenor.</remarks>
        private double GetLowerWeight(double upperBoundTenor, double lowerBoundTenor, double riskFactorTenor)
        {
            return (upperBoundTenor - riskFactorTenor) / (upperBoundTenor - lowerBoundTenor);
        }

        /// <summary>
        /// Sorts the list of points (and corresponding index list) and the risk factors in order of tenor.
        /// </summary>
        private void SortIndexesRiskFactorsAndPoints(ref List<int> indexes, ref List<double> points)
        {
            fRiskFactorTenors.Sort();
            SortedDictionary<double, int> tenorIndexDictionary = new SortedDictionary<double, int>();
            for (int i = 0; i < points.Count; ++i)
                tenorIndexDictionary.Add(points[i], indexes[i]);

            points = tenorIndexDictionary.Keys.ToList();
            indexes = tenorIndexDictionary.Values.ToList();
        }
    }
}