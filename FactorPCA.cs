/// <author>
/// Philip Koop, Alastair Wilkins, Jenny Lee, Gavin McGarvie
/// </author>
/// <owner>
/// Alastair Wilkins
/// </owner>
/// <summary>
/// n factor PCA model for interest rates driven by Ornstein-Uhlenbeck risk factors.
/// The Eigenvectors are the eigenvectors of either 
/// the correlation matrix or the covariance matrix of the zero coupon rates.
/// </summary>
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    public enum DriftMethod
    {
        Drift_To_Blend, Log_Drift_To_Blend, Drift_To_Forward
    }

    public enum DistributionType2
    {
        Lognormal, Normal
    }

    public enum PCSource
    {
        Correlation, Covariance
    }

    /// <summary>
    /// Ornstein-Uhlenbeck risk factor for interest rates.
    /// </summary>
    [Serializable]
    [System.ComponentModel.DisplayName("Interest Rate Ornstein Uhlenbeck Process")]
    public class InterestRateOUProcess : OrnsteinUhlenbeckProcess
    {
    }

    /// <summary>
    /// List of driver processes and methods to calculate weighted sum of process values.
    /// </summary>
    public class WeightedProcessList<T> : List<T>
        where T : RiskFactor
    {
        public WeightedProcessList(int size)
            : base(size)
        {
        }

        /// <summary>
        /// Weighted sum of process values at time t.
        /// </summary>
        public void WeightedSum(Vector vout, Vector weights, double t)
        {
            vout.Clear();

            if (Count == 0)
                return;

            // Get curve interpolation details for time t
            double phi;
            int index1, index2;
            VectorCurve path0 = this[0].Path();
            path0.InterpolationConstants(t, out phi, out index1, out index2);

            if (index1 < 0)
                return;

            // Unroll the loop
            VectorEngine.Current.DisableLoopDetection();

            // We use cached vectors here of the same type as the type
            // stored in the VectorCurve, otherwise some of the operations
            // below will fail
            using (var cache = Vector.Cache(path0.VectorSize, path0.Type))
            {

                Vector sum = cache.GetClear();

                for (int i = 0; i < Count; ++i)
                {
                    double a1 = (1.0 - phi) * weights[i];
                    double a2 = phi * weights[i];

                    VectorCurve path = this[i].Path();
                    sum.AddProduct(a1, path.Y[index1]);
                    sum.AddProduct(a2, path.Y[index2]);
                }

                // Convert to double vector
                vout.Assign(sum);
            }

            VectorEngine.Current.EnableLoopDetection();
        }

        /// <summary>
        /// Weighted sum of process values at time t on this scenario.
        /// </summary>
        public double WeightedSum(int scenario, Vector weights, double t)
        {
            if (Count == 0)
                return 0.0;

            // Get curve interpolation details for time t
            double phi;
            int index1, index2;
            this[0].Path().InterpolationConstants(t, out phi, out index1, out index2);

            if (index1 < 0)
                return 0.0;

            double weightedSum = 0.0;
            for (int i = 0; i < Count; ++i)
            {
                double a1 = (1.0 - phi) * weights[i];
                double a2 = phi * weights[i];

                VectorCurve path = this[i].Path();
                weightedSum += a1 * path.Y[index1][scenario] + a2 * path.Y[index2][scenario];
            }

            return weightedSum;
        }
    }

    /// <summary>
    /// List of (eigenvector, eigenvalue) items.
    /// </summary>
    [Serializable]
    public class EigenList<V> : DisplayableList<Eigen<V>>
        where V : IStringConverter, ICloneable, new()
    {
        public EigenList(int dimension)
        {
            for (int i = 0; i < dimension; ++i)
            {
                this.Add(new Eigen<V>());
            }
        }

        /// <summary>
        /// Assign to this list from the given source. Does a deep copy.
        /// </summary>
        public void Assign(EigenList<V> source)
        {
            if (Object.ReferenceEquals(this, source))
                return;

            this.Clear();

            foreach (Eigen<V> sourceEigen in source)
            {
                var eigen = new Eigen<V>();
                eigen.Assign(sourceEigen);
                this.Add(eigen);
            }
        }
    }

    /// <summary>
    /// Eigenvector in vector space V, and corresponding eigenvalue.
    /// </summary>
    [Serializable]
    public class Eigen<V> : IStringConverter
        where V : IStringConverter, ICloneable, new()
    {
        public Eigen()
        {
            Eigenvector = new V();
        }

        public V Eigenvector
        {
            get; set;
        }

        public double Eigenvalue
        {
            get; set;
        }

        /// <summary>
        /// Return string representation.
        /// </summary>
        public override string ToString()
        {
            return Property.GetPropPacked(this);
        }

        /// <summary>
        /// Construct from string representation.
        /// </summary>
        public void FromString(string value)
        {
            string[] parts = value.Split(new char[] { '\\' });

            if (parts.Length <= 1)
            {
                Property.SetPropPacked(this, value);
            }
            else
            {
                // Old string format: <eigenvector string>\Eigenvalue=<value>
                Property.SetPropPacked(this, parts[1]);
                Eigenvector.FromString(parts[0]);
            }
        }

        /// <summary>
        /// Assign to this pair from the given source. Does a deep copy.
        /// </summary>
        public void Assign(Eigen<V> source)
        {
            if (Object.ReferenceEquals(this, source))
                return;

            // be careful to do deep copy
            Eigenvector = (V)(source.Eigenvector.Clone());

            Eigenvalue  = source.Eigenvalue;
        }
    }

    /// <summary>
    /// Interest rate model driven by multiple Ornstein-Uhlenbeck
    /// processes for principal components of key zero-coupon rates.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("PCA Interest Rate Model")]
    public class PCAInterestRateModel : InterestRateModel, ICorrelatedNormalCoefficients
    {
        [NonSerialized]
        private Vector fBetasAtTenor;
        protected double fAlpha = 0.0; // Mean-reversion speed
        protected RateCurve fTheta = new RateCurve(); // Long-run mean of rates
        protected RateCurve fSigma = new RateCurve(); // Annualized volatility of rates
        protected EigenList<RateCurve> fEigenvectors = new EigenList<RateCurve>(0);
        protected DriftMethod fDriftMethod = DriftMethod.Drift_To_Forward;
        protected PCSource fPCSource = PCSource.Covariance;
        [NonSerialized]
        protected WeightedProcessList<InterestRateOUProcess> fProcesses = null;
        [NonSerialized]
        protected RateCurve[] fWeightCurves = null;

        public double Reversion_Speed
        {
            get { return fAlpha;            } set { SetAlpha(value);            }
        }

        public RateCurve Historical_Yield
        {
            get { return fTheta;            } set { fTheta.Assign(value);       }
        }

        public RateCurve Yield_Volatility
        {
            get { return fSigma;            } set { fSigma.Assign(value);       }
        }

        public EigenList<RateCurve> Eigenvectors
        {
            get { return fEigenvectors;     } set { SetEigenvectors(value);     }
        }

        public DriftMethod Rate_Drift_Model
        {
            get { return fDriftMethod;      } set { fDriftMethod      = value;  }
        }

        public PCSource Princ_Comp_Source
        {
            get { return fPCSource;         } set { fPCSource         = value;  }
        }

        public ProbabilityDistribution Distribution_Type
        {
            get;                              set ;
        }

        /// <summary>
        /// The ID of Risk Factor whose Correlated Normals will be used for diffusing
        /// </summary>
        public string Correlated_Normals
        {
            get;
            set;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (PCAInterestRateModel)to;

            // Properties
            obj.Reversion_Speed = this.Reversion_Speed;
            obj.Historical_Yield = this.Historical_Yield;
            obj.Yield_Volatility = this.Yield_Volatility;
            obj.Eigenvectors = this.Eigenvectors;
            obj.Rate_Drift_Model = this.Rate_Drift_Model;
            obj.Princ_Comp_Source = this.Princ_Comp_Source;
            obj.Distribution_Type = this.Distribution_Type;
            obj.Correlated_Normals = Correlated_Normals;

            // Fields
        }

        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);
            if (Distribution_Type == ProbabilityDistribution.Normal && Rate_Drift_Model == DriftMethod.Log_Drift_To_Blend)
                errors.Add(ErrorLevel.Error, string.Format(CultureInfo.InvariantCulture, "Rate_Drift_Model cannot be Log_Drift_To_Blend if Distribution_Type is Normal for " + Description()));
        }

        /// <summary>
        /// Number of PC factors.
        /// </summary>
        public int GetDimension()
        {
            return fEigenvectors.Count;
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            int n = GetDimension();
            fProcesses = new WeightedProcessList<InterestRateOUProcess>(n);

            var correlatedNormalsIdCreator = FactorUtils.CreateCorrelatedNormalsIdCreator(Correlated_Normals);
            for (int i = 0; i < n; ++i)
            {
                var process = FactorUtils.CreateProcess<InterestRateOUProcess>(fID.ToCode(), i, riskFactors, correlatedNormalsIdCreator);
                process.Reversion_Speed = fAlpha;
                fProcesses.Add(process);
            }
        }

        /// <summary>
        /// Return discount factor at time t for time u.
        /// </summary>
        public override void GetValue(Vector vout, double t, double u)
        {
            if (t <= 0.0)
            {
                vout.Assign(VectorMath.Exp(-fPriceFactor.GetVectorCurve()[u] * u));
                return;
            }
            else if (t >= u)
            {
                vout.Assign(1.0);
                return;
            }

            // Calculate the parameters for the given horizon
            double tenor = Math.Max(CalcUtils.MinTime, u - t);
            double sigma;

            if (fProcesses.Count == 0)
            {
                // Deterministic case: set sigma and process value to zero
                sigma = 0.0;
                vout.Clear();
            }
            else
            {
                sigma = fSigma[tenor];

                // Get weights at this tenor by interpolating or extrapolating weight curves
                for (int i = 0; i < fBetasAtTenor.Count; ++i)
                    fBetasAtTenor[i] = fWeightCurves[i][tenor];

                // Calculate normalized weights (betas)
                double norm = fBetasAtTenor.Norm();
                if (norm > 0.0)
                    fBetasAtTenor.MultiplyBy(1.0 / norm);

                // Stochastic part of the exponential term
                fProcesses.WeightedSum(vout, fBetasAtTenor, t);
            }

            // Calculate rate
            using (var cache = Vector.CacheLike(vout))
            {
                Vector mean = cache.Get();
                double drift;
                CalculateMeanDrift(t, u, tenor, sigma, mean, out drift);
                EvolveRate(vout, mean, drift, sigma);
            }

            // Convert rate to discount factor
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
        /// Clear any caches and prepare for calculation.
        /// </summary>
        public override void Prepare(PriceFactorList factors)
        {
            base.Prepare(factors);
            CalculateWeightCurves();
            CreateOrClearBetaVector();
        }

        /// <summary>
        /// ICorrelatedNormalCoefficients implementation.
        /// For each correlated normal in modelCorrelatedNormals, adds a row to coefficientMatrix giving the
        /// coeeficients of that correlated normal with respect the factors in the statistics set.
        /// </summary>
        public virtual void CalculateCoefficients(IStatistics statistics, Type priceFactorType, RiskFactorList modelCorrelatedNormals, List<int> modelCorrelatedNormalIndexes, CoefficientMatrix coefficientMatrix)
        {
            if (modelCorrelatedNormalIndexes.Count != GetDimension())
                throw new CalibrationException(string.Format("Incorrect number of correlated noramls for {0}.", GetKey()));

            // Get indexes of interest rates in statistics set
            List<int> indexes;
            List<double > terms;
            StatisticsHelper.FindEntries(statistics, priceFactorType.Name, fID, out indexes, out terms);
            if (indexes.Count == 0)
                return; // No statistics for price factor

            double[] vols  = new double[indexes.Count];
            for (int i = 0; i < indexes.Count; ++i)
            {
                vols[i]  = Princ_Comp_Source == PCSource.Covariance ? Yield_Volatility[terms[i]] : 1.0;
            }

            CorrelationsCalibration.CalculatePCACoefficients(GetDimension(), indexes, modelCorrelatedNormalIndexes, i => fEigenvectors[i].Eigenvalue, (i, j) => fEigenvectors[i].Eigenvector[terms[j]], vols, coefficientMatrix);
        }

        /// <summary>
        /// Set mean reversion rate.
        /// </summary>
        /// <remarks>Set to exactly zero if value is too close to zero.</remarks>
        protected void SetAlpha(double value)
        {
            fAlpha = Math.Abs(value) >= CalcUtils.MinReversionRate ? value : 0.0;

            if (fProcesses != null)
            {
                foreach (InterestRateOUProcess process in fProcesses)
                {
                    process.Reversion_Speed = fAlpha;
                }
            }
        }

        /// <summary>
        /// Set eigenvector curves.
        /// </summary>
        protected void SetEigenvectors(EigenList<RateCurve> value)
        {
            fEigenvectors.Assign(value);
            fWeightCurves = null;
        }

        /// <summary>
        /// Calculate the weight curves from the eigenvalues and eigenvector curves.
        /// </summary>
        private void CalculateWeightCurves()
        {
            if (fWeightCurves != null)
                return;

            int n = GetDimension();
            fWeightCurves = new RateCurve[n];

            for (int i = 0; i < n; ++i)
            {
                double eigenvalue     = fEigenvectors[i].Eigenvalue;
                double rootEigenvalue = Math.Sqrt(Math.Max(eigenvalue, 0.0));

                // Create a curve with same time points as fSigma
                fWeightCurves[i] = new RateCurve();
                fWeightCurves[i].Assign(fSigma);

                for (int j = 0; j < fSigma.Count; ++j)
                {
                    double term    = fSigma.X[j];
                    double vol     = fSigma.Y[j];
                    double overVol = fPCSource == PCSource.Covariance && vol != 0.0 ? 1.0 / vol : 1.0;
                    double weight  = overVol * fEigenvectors[i].Eigenvector[term] * rootEigenvalue;
                    fWeightCurves[i].Y[j] = weight;
                }
            }
        }

        /// <summary>
        /// Create a new vector of betas when necessary, or clear the existing vector.
        /// </summary>
        private void CreateOrClearBetaVector()
        {
            int n = GetDimension();
            if (fBetasAtTenor == null || fBetasAtTenor.Count != n)
                fBetasAtTenor = Vector.Create(n);
            else
                fBetasAtTenor.Clear();
        }

        /// <summary>
        /// Gets the rate from the stochastic term and the mean.
        /// </summary>
        /// <remarks> the initial value of rate must be the stochastic term </remarks>
        private void EvolveRate(Vector rate, Vector mean, double drift, double sigma)
        {
            if (Distribution_Type == ProbabilityDistribution.Lognormal)
            {
                rate.Assign(mean * VectorMath.Exp(drift + sigma * rate));
            }
            else
                rate.Assign(mean + sigma * rate);
        }

        /// <summary>
        /// Calculate contributions to mean rate.
        /// </summary>
        private void CalculateMeanDrift(double t, double u, double tenor, double sigma, Vector mean, out double drift)
        {
            drift = 0.0;

            var curve = fPriceFactor.GetVectorCurve();

            if (fAlpha == 0.0)
            {
                // First deal with case of small or zero mean reversion rate
                if (fDriftMethod == DriftMethod.Drift_To_Forward)
                    mean.Assign((curve[u] * u - curve[t] * t) / tenor);
                else
                    mean.Assign(curve[tenor]);

                if (Distribution_Type == ProbabilityDistribution.Lognormal)
                    drift = -0.5 * sigma * sigma * t;

                return;
            }

            double exp = Math.Exp(-fAlpha * t);

            if (fDriftMethod == DriftMethod.Drift_To_Forward)
            {
                // Drift to implied forward rate
                mean.Assign((curve[u] * u - curve[t] * t) / tenor);
            }
            else if (fDriftMethod == DriftMethod.Drift_To_Blend)
            {
                // Drift to blend of current rate and long run mean.
                // When Distribution_Type == Normal, the rate is an OU process.
                mean.Assign(exp * curve[tenor] + (1.0 - exp) * fTheta[tenor]);
            }
            else // fDriftMethod == DriftMethod.Log_Drift_To_Blend (only for Distribution_Type == Lognormal)
            {
                // The log rate is an OU process 
                mean.Assign(1.0);
                double logTheta = Math.Log(Math.Max(fTheta[tenor],             CalcUtils.MinInterestRate)) - 0.25 * sigma * sigma / fAlpha; // long run mean of log rate
                double logRate0 = Math.Log(Math.Max(fPriceFactor.Curve[tenor], CalcUtils.MinInterestRate));
                drift = exp * logRate0 + (1.0 - exp) * logTheta;
            }

            if (Distribution_Type == ProbabilityDistribution.Lognormal && fDriftMethod != DriftMethod.Log_Drift_To_Blend)
            {
                // Subtract half variance of weighted sum of OU process
                drift = -0.25 * sigma * sigma * (1.0 - exp * exp) / fAlpha;
            }
        }
    }
}