/// <author>
/// Andy Hudson, Justin Chan
/// </author>
/// <owner>
/// Andy Hudson
/// </owner>
/// <summary>
/// An n-factor PCA model for the stochastic evolution of the forward price curve.
/// </summary>
using System;
using System.Collections.Generic;
using System.Linq;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Specialization of simple Wiener process, needed to specify unique correlations.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Multi Factor Clewlow Strickland Process")]
    public class MultiFactorCSProcess : WienerProcess
    {
    }

    /// <summary>
    /// Risk model to simulate evolution of forward price curve using N independent stochastic drivers.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Multi Factor Clewlow Strickland Forward Price Model")]
    public class CSMultiFactorForwardPriceModel : ForwardPriceModel, ICorrelatedNormalCoefficients
    {
        protected VolatilitiesList fInstantaneousVols = new VolatilitiesList(fNumOfFactors);
        protected DriftsList fInstantaneousDrift = new DriftsList();
        [NonSerialized]
        protected MultiFactorCSProcess[] fProcesses = null;
        [NonSerialized]
        protected Dictionary<ValuePair<double>, double>[] fIntegratedVols = null;
        [NonSerialized]
        protected Dictionary<ValuePair<double>, double> fIntegratedDrift = null;

        private const int fNumOfFactors = 3;

        public VolatilitiesList InstantaneousVols
        {
            get { return fInstantaneousVols; }  set { if (value.Count == NumOfFactors()) fInstantaneousVols.Assign(value); }
        }

        public DriftsList InstantaneousDrift
        {
            get { return fInstantaneousDrift; } set { if (value.Count == 1) fInstantaneousDrift.Assign(value); }
        }

        /// <summary>
        /// Return the number of dimensions (stochastic drivers) in the model.
        /// </summary>
        private int Dimensions
        {
            get
            {
                return fInstantaneousVols.Count;
            }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (CSMultiFactorForwardPriceModel)to;

            // Properties
            obj.InstantaneousVols = this.InstantaneousVols;
            obj.InstantaneousDrift = this.InstantaneousDrift;

            // Fields
        }

        /// <summary>
        /// Returns number of PCA factors used in model.
        /// </summary>
        public int NumOfFactors()
        {
            return fNumOfFactors;
        }

        /// <summary>
        /// Cache risk factors.
        /// </summary>
        public override void AttachProcesses(RiskFactorList RiskFactors)
        {
            fProcesses       = new MultiFactorCSProcess[Dimensions];
            fIntegratedVols  = new Dictionary<ValuePair<double>, double>[Dimensions];
            fIntegratedDrift = new Dictionary<ValuePair<double>,double>();

            for (int i = 0; i < Dimensions; i++)
            {
                fProcesses[i]      = RiskFactors.Register<MultiFactorCSProcess>(new string[] { fID.ToString(), "PC" + Convert.ToString(i + 1) });
                fIntegratedVols[i] = new Dictionary<ValuePair<double>, double>();
            }
        }

        /// <inheritdoc />
        public virtual void CalculateCoefficients(IStatistics statistics, Type priceFactorType, RiskFactorList modelCorrelatedNormals, List<int> modelCorrelatedNormalIndexes, CoefficientMatrix coefficientMatrix)
        {
            if (modelCorrelatedNormalIndexes.Count != Dimensions)
                throw new CalibrationException(string.Format("Incorrect number of correlated normals for {0}.", GetKey()));

            // Get indexes of forward prices in statistics set
            List<int> indexes;
            List<double> terms;
            StatisticsHelper.FindEntries(statistics, priceFactorType.Name, fID, out indexes, out terms);
            if (indexes.Count != terms.Count)
                throw new CalibrationException(string.Format("The number of forward price indexes for {0} does not match the number of terms.", GetKey()));

            if (terms.Count == 0)
                return; // No statistics for price factor

            var vols = indexes.Select(index => statistics.GetStatistic(index, BasePlugInStatisticsCalculations.VolatilityString, ReturnMethod.Log)).ToArray();

            int numFactors = Math.Min(Dimensions, indexes.Count);
            int primaryRow = modelCorrelatedNormalIndexes[0];
            for (int d = 0; d < numFactors; ++d)
            {
                // Set the coefficients for PC factor d and the forward price term indexed by i.
                CoefficientRow row = new CoefficientRow(primaryRow);
                for (int i = 0; i < indexes.Count; ++i)
                    row[indexes[i]] = InstantaneousVols[d].Volatility.Y[i] * vols[i];

                coefficientMatrix[modelCorrelatedNormalIndexes[d]] = row;
            }
        }

        /// <summary>
        /// Get stochastic integral \int_0^t sigma(u,T)^2 du for (index)th instantaneous vol sigma.
        /// This data is invariant from one scenario to the next so cache it once calculated.
        /// </summary>
        /// <remark>
        /// In this case, sigma(t,T) = sigma(T-t) is piecewise constant w.r.t (T-t). Hence, simple transformation
        /// reveals that integral \int_0^t sigma(u,T)^2 du = \int_{T-t}^T sigma(v)^2 dv, where v = T-u, which is what is
        /// actually computed below.
        /// 
        /// Note that as the forward price matures, it will see volatilities vol.Y[indexOfT], vol.Y[indexOfT-1], vol.Y[indexOfT-2], etc
        /// </remark>
        protected double GetVariance(int index, double t, double T)
        {
            double    tenor = T - t;
            RateCurve vol   = InstantaneousVols[index].Volatility;

            if (t <= 0.0 || tenor < 0.0 || vol.Count == 0)
                return 0.0;

            double            variance = 0.0;
            ValuePair<double> coords   = new ValuePair<double>(t, T);
            if (!fIntegratedVols[index].TryGetValue(coords, out variance))
            {
                // First, find location of indexOfT such that it is the largest indexOfT that vol.X[indexOfT] <= T
                int indexOfT = vol.X.Count;
                do
                    indexOfT--;
                while (vol.X[indexOfT] > T && indexOfT > 0);

                double vUpper = T;
                double vLower = T;

                // If vol.X[indexOfT] is less than T, we will integrate from  vol.X[indexOfT] to T with vol vol.Y[indexOfT+1]
                if (vol.X[indexOfT] < T)
                {
                    int volIndex = Math.Min(indexOfT + 1, vol.Y.Count - 1);  // if T is so large that it's out of bounds of vol.X, then we simply use vol at the longest maturity available (i.e., flat extrapolation)
                    variance    += Math.Min(T - vol.X[indexOfT], t) * vol.Y[volIndex] * vol.Y[volIndex]; // If integration range is too short, instead of integrating from vol.X[indexOfT] to T, we will integrate from T-t to T instead.
                    vUpper       = Math.Max(vol.X[indexOfT], tenor);
                    vLower       = Math.Max(vol.X[indexOfT], tenor);
                }

                // Piecewise integration from vol.Y[indexOfT] down to reltiveMaturity piecewisely
                for (int i = indexOfT; vLower > tenor; i--)
                {
                    vLower    = i != 0 ? Math.Max(vol.X[i - 1], tenor) : tenor; // if i reaches zero, we will integrate rest of the way with volatility vol.Y[0] (i.e., flat extrapolation of vol)
                    variance += (vUpper - vLower) * vol.Y[i] * vol.Y[i]; // As a particular forward price matures, the dynamics seen by it has piece-wise constant vol
                    vUpper    = vLower;
                }

                fIntegratedVols[index][coords] = variance;
            }

            return variance;
        }

        /// <summary>
        /// Get stochastic integral \int_0^t mu(t, T) du for instantaneous drift mu.
        /// This data is invariant from one scenario to the next so cache it once calculated.
        /// </summary>
        /// <remark>
        /// In this case, mu(t,T) = mu(T-t) is piecewise constant w.r.t (T-t). Hence, simple transformation
        /// reveals that integral \int_0^t mu(u,T)^2 du = \int_{T-t}^T mu(v)^2 dv, where v = T-u, which is what is
        /// actually computed below.
        /// 
        /// Note that as the forward price matures, it will see drifts drift.Y[indexOfT], drift.Y[indexOfT-1], drift.Y[indexOfT-2], etc
        /// </remark>
        protected double GetMean(double t, double T)
        {
            double    tenor = T - t;
            RateCurve mu    = InstantaneousDrift[0].Drift;

            if (t <= 0.0 || tenor < 0.0 || mu.Count == 0)
                return 0.0;

            double            mean     = 0.0;
            ValuePair<double> coords   = new ValuePair<double>(t, T);
            if (!fIntegratedDrift.TryGetValue(coords, out mean))
            {
                // First, find location of indexOfT such that it is the largest indexOfT that mu.X[indexOfT] <= T
                int indexOfT = mu.X.Count;

                do
                    indexOfT--;
                while (mu.X[indexOfT] > T && indexOfT > 0);

                double vUpper = T;
                double vLower = T;
                // If mu.X[indexOfT] is less than T, we will integrate from  mu.X[indexOfT] to T with drift mu.Y[indexOfT+1]
                if (mu.X[indexOfT] < T)
                {
                    int volIndex = Math.Min(indexOfT + 1, mu.Y.Count - 1);  // if T is so large that it's out of bounds of mu.X, then we simply use mu at the longest maturity available (i.e., flat extrapolation)
                    mean        += Math.Min(T - mu.X[indexOfT], t) * mu.Y[volIndex] * mu.Y[volIndex]; // If integration range is too short, instead of integrating from vol.X[indexOfT] to T, we will integrate from T-t to T instead.
                    vUpper       = Math.Max(mu.X[indexOfT], tenor);
                    vLower       = Math.Max(mu.X[indexOfT], tenor);
                }

                // Piecewise integration from mu.Y[indexOfT] down to reltiveMaturity piecewisely
                for (int i = indexOfT; vLower > tenor; i--)
                {
                    vLower    = i != 0 ? Math.Max(mu.X[i - 1], tenor) : tenor; // if i reaches zero, we will integrate rest of the way with drift mu.Y[0] (i.e., flat extrapolation of drift)
                    mean     += (vUpper - vLower) * mu.Y[i]; // As a particular forward price matures, the dynamics seen by it has piece-wise constant drift
                    vUpper    = vLower;
                }

                fIntegratedDrift[coords] = mean;
            }

            return mean;
        }

        /// <summary>
        /// Get stochastic integral \int_0^t sigma(u,T)dW(u) for (index)th instantaneous vol sigma and stochastic process W.
        /// </summary>
        /// <remark>
        /// Note that as the forward price matures, it will see volatilities vol.Y[indexOfT], vol.Y[indexOfT-1], vol.Y[indexOfT-2], etc
        /// </remark>
        protected void GetStochasticIntegral(Vector vout, int index, double t, double T)
        {
            vout.Clear();

            double tenor = T - t;
            RateCurve vol = InstantaneousVols[index].Volatility;

            if (t <= 0.0 || tenor < 0.0 || vol.Count == 0)
                return;

            using (var cache = Vector.CacheLike(vout))
            {
                Vector newStochasticPath = cache.Get();
                Vector stochasticPath = cache.GetClear();
                VectorCurve path = fProcesses[index].Path();

                // First, find location of indexOfT such that it is the largest indexOfT that vol.X[indexOfT] <= T
                int indexOfT = vol.X.Count;
                do
                    indexOfT--;
                while (vol.X[indexOfT] > T && indexOfT > 0);

                double vLower = T;

                // If vol.X[indexOfT] is less than T, we will integrate from  vol.X[indexOfT] to T with vol vol.Y[indexOfT+1]
                if (vol.X[indexOfT] < T)
                {
                    int volIndex = Math.Min(indexOfT + 1, vol.Y.Count - 1);  // if T is so large that it's out of bounds of vol.X, then we simply use vol at the longest maturity available (i.e., flat extrapolation)
                    path.GetValue(newStochasticPath, Math.Min(T - vol.X[indexOfT], t)); // Simulated time is from 0 to min(T - vol.X[indexOfT], t)
                    vout.Add(vol.Y[volIndex] * (newStochasticPath - stochasticPath));
                    stochasticPath.Assign(newStochasticPath);
                    vLower = Math.Max(vol.X[indexOfT], tenor);
                }

                // Piecewise integration from vol.Y[indexOfT] down to reltiveMaturity piecewisely
                // Note that the variable vLower = T - u. Therefore, as we integrate from u = 0 to u = t, vLower is actually going from T down to (T - t)
                for (int i = indexOfT; vLower > tenor; i--)
                {
                    vLower = i != 0 ? Math.Max(vol.X[i - 1], tenor) : tenor; // if i reaches zero, we will integrate rest of the way with volatility vol.Y[0] (i.e., flat extrapolation of vol)
                    path.GetValue(newStochasticPath, T - vLower);
                    vout.Add(vol.Y[i] * (newStochasticPath - stochasticPath)); // As a particular forward price matures, the dynamics seen by it has piece-wise constant vol
                    stochasticPath.Assign(newStochasticPath);
                }
            }
        }

        /// <summary>
        /// Get forward price as of time t for contract with delivery PriceDate.
        /// </summary>
        protected override void CalculateValue(Vector vout, double t, TDate PriceDate)
        {
            vout.Assign(fPriceFactor.Curve[PriceDate]);

            if (t > 0 && InstantaneousVols.Count > 0)
            {
                double priceDate = fPriceFactor.Curve.GetNextPoint(PriceDate);
                double valueDate = (CalcUtils.YearsToDays(t) + fPriceFactor.fParent.BaseDate);
                if (valueDate > priceDate)
                    t = CalcUtils.DaysToYears(priceDate - fPriceFactor.fParent.BaseDate); // if historical prices are requested, simulate only up to the date they were fixed

                using (var cache = Vector.CacheLike(vout))
                {
                    double T         = CalcUtils.DaysToYears(priceDate - fPriceFactor.fParent.BaseDate); // Maturity of forward price
                    Vector integral  = cache.Get();
                    Vector sigmaExp  = cache.GetClear();
                    Vector meanExp   = cache.GetClear();
                    for (int index = 0; index < NumOfFactors(); ++index)
                    {
                        GetStochasticIntegral(integral, index, t, T);
                        sigmaExp.Add(-0.5 * GetVariance(index, t, T) + integral);  // the exponent is \int_0^t [0.5 * sigma(u,T)^2 du + sigma(u,T)dW(u)]
                    }

                    meanExp.Add(GetMean(t, T));

                    vout.MultiplyBy(VectorMath.Exp(meanExp + sigmaExp));
                }
            }
        }
    }

    /// <summary>
    /// Displayable volatility curve.
    /// </summary>
    [Serializable]
    public class InstantaneousVolCurve : IStringConverter
    {
        protected RateCurve fVolatility = new RateCurve();

        public RateCurve Volatility
        {
            get { return fVolatility; } set { fVolatility.Assign(value); }
        }

        /// <summary>
        /// Store curve as string.
        /// </summary>
        public override string ToString()
        {
            return Volatility.ToString();
        }

        /// <summary>
        /// Construct curve from string.
        /// </summary>
        public void FromString(string value)
        {
            Volatility.FromString(value);
        }

        /// <summary>
        /// Copy instantaneous vol curve from source to this.
        /// </summary>
        public void Assign(InstantaneousVolCurve Source)
        {
            if (Object.ReferenceEquals(this, Source))
                return;

            fVolatility.Assign(Source.Volatility);
        }
    }

    /// <summary>
    /// List of displayable volatility curves.
    /// </summary>
    [Serializable]
    public class VolatilitiesList : DisplayableList<InstantaneousVolCurve>
    {
        /// <summary>
        /// Constructor. Initialise vol curves.
        /// </summary>
        public VolatilitiesList(int dim)
        {
            for (int i = 0; i < dim; i++)
            {
                this.Add(new InstantaneousVolCurve());
            }
        }

        /// <summary>
        /// Deep copy of a list of InstantaneousVolCurve to another.
        /// </summary>
        public void Assign(DisplayableList<InstantaneousVolCurve> source)
        {
            if (Object.ReferenceEquals(this, source))
                return;

            this.Clear();
            foreach (InstantaneousVolCurve sourceCurve in source)
            {
                var volCurve = new InstantaneousVolCurve();
                volCurve.Assign(sourceCurve);
                this.Add(volCurve);
            }
        }
    }

    /// <summary>
    /// Displayable drift curve.
    /// </summary>
    [Serializable]
    public class InstantaneousDriftCurve : IStringConverter
    {
        protected RateCurve fDrift = new RateCurve();

        public RateCurve Drift
        {
            get { return fDrift; } set { fDrift = value; }
        }

        /// <summary>
        /// Store curve as string.
        /// </summary>
        public override string ToString()
        {
            return Drift.ToString();
        }

        /// <summary>
        /// Construct curve from string.
        /// </summary>
        public void FromString(string value)
        {
            Drift.FromString(value);
        }

        /// <summary>
        /// Copy instantaneous drift curve from source to this.
        /// </summary>
        public void Assign(InstantaneousDriftCurve Source)
        {
            if (Object.ReferenceEquals(this, Source))
                return;

            fDrift.Assign(Source.Drift);
        }
    }

    /// <summary>
    /// List of displayable drift curves.
    /// </summary>
    [Serializable]
    public class DriftsList : DisplayableList<InstantaneousDriftCurve>
    {
        /// <summary>
        /// Constructor. Initialise vol curves.
        /// </summary>
        public DriftsList()
        {
            this.Add(new InstantaneousDriftCurve());
        }

        /// <summary>
        /// Deep copy of a list of InstantaneousVolCurve to another.
        /// </summary>
        public void Assign(DisplayableList<InstantaneousDriftCurve> source)
        {
            if (Object.ReferenceEquals(this, source))
                return;

            this.Clear();
            foreach (InstantaneousDriftCurve sourceCurve in source)
            {
                var volCurve = new InstantaneousDriftCurve();
                volCurve.Assign(sourceCurve);
                this.Add(volCurve);
            }
        }
    }
}