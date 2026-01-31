/// <author>
/// Alastair Wilkins
/// </author>
/// <owner>
/// Alastair Wilkins
/// </owner>
/// <summary>
/// PCA models for volatility price factors.
/// </summary>
using System;
using System.Collections.Generic;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Generic base class for PCA models of volatility.
    /// </summary>
    [Serializable]
    public abstract class PCAVolModel<SurfaceClass, PriceClass, RiskClass> : GenericModel<PriceClass>
        where SurfaceClass : VolSurface, new()
        where PriceClass : class, IPriceFactor
        where RiskClass : OrnsteinUhlenbeckProcess, new()
    {
        protected double fAlpha = 0.0; // Mean reversion speed
        protected SurfaceClass fTheta = new SurfaceClass(); // Long-run mean of volatility
        protected EigenList<SurfaceClass> fEigenvectors = new EigenList<SurfaceClass>(0); // Eigenvalues and eigenvectors
        [NonSerialized]
        protected List<RiskClass> fProcesses = null;

        public double Reversion_Speed
        {
            get { return fAlpha;        } set { SetAlpha(value); }
        }

        public SurfaceClass Historical_Surface
        {
            get { return fTheta;        } set { fTheta.Surface.Assign(value.Surface); }
        }

        public EigenList<SurfaceClass> Eigenvectors
        {
            get { return fEigenvectors; } set { SetEigenVectors(value); }
        }

        private void SetEigenVectors(EigenList<SurfaceClass> source)
        {
            fEigenvectors.Assign(source);
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (PCAVolModel<SurfaceClass, PriceClass, RiskClass>)to;

            // Properties
            obj.Reversion_Speed = this.Reversion_Speed;
            obj.Historical_Surface = this.Historical_Surface;
            obj.Eigenvectors = this.Eigenvectors;

            // Fields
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
            fProcesses = new List<RiskClass>(n);
            for (int i = 0; i < n; ++i)
            {
                RiskClass process = riskFactors.Register<RiskClass>(new string[] { fID.ToString(), "PC" + Convert.ToString(i + 1) });
                process.Reversion_Speed = fAlpha;
                fProcesses.Add(process);
            }
        }

        /// <summary>
        /// IRiskFactorCoefficients implementation.
        /// For each risk factor in modelRiskFactors, adds a row to coefficientMatrix giving the
        /// coeeficients of that risk factor with respect the factors in the statistics set.
        /// </summary>
        public virtual void CalculateCoefficients(IStatistics statistics, Type priceFactorType, RiskFactorList modelRiskFactors, List<int> modelRiskFactorIndexes, CoefficientMatrix coefficientMatrix)
        {
            if (modelRiskFactorIndexes.Count != GetDimension())
                throw new CalibrationException(string.Format("Incorrect number of risk factors for {0}.", GetKey()));

            // Get indexes of interest rates in statistics set
            List<int> indexes;
            List<string> points;
            List<double> reversionVols, reversionSpeeds, longRunMeans;
            StatisticsHelper.GetMeanReversionStatistics(statistics, priceFactorType, fID, ReturnMethod.Log, out indexes, out points, out reversionVols, out reversionSpeeds, out longRunMeans);
            if (indexes.Count == 0)
                return; // No statistics for price factor

            int primaryRow = -1;
            for (int k = 0; k < GetDimension(); ++k)
            {
                if (primaryRow < 0)
                    primaryRow = modelRiskFactorIndexes[k];

                double overRootEigenvalue = fEigenvectors[k].Eigenvalue;
                overRootEigenvalue = overRootEigenvalue > 0.0 ? 1.0 / Math.Sqrt(overRootEigenvalue) : 0.0;

                // Set the coefficients for this PC factor
                CoefficientRow row = new CoefficientRow(primaryRow);
                for (int i = 0; i < indexes.Count; ++i)
                {
                    // Set the coefficent for this PC factor and surface point
                    VolSurface.Point point = fTheta.PointFromString(points[i]);
                    row[indexes[i]] = overRootEigenvalue * reversionVols[i] * fEigenvectors[k].Eigenvector.GetValue(point);
                }
                coefficientMatrix[modelRiskFactorIndexes[k]] = row;
            }
        }

        /// <summary>
        /// Calculate volatility at time t for this surface point from 
        /// the initial volatility for this surface point that is passed in.
        /// </summary>
        protected void EvolveVolatility(Vector volatility, double t, VolSurface.VectorPoint point)
        {
            if (t <= 0.0)
                return;

            using (var cache = Vector.CacheLike(volatility))
            {
                // Get value from long run mean surface
                Vector theta = cache.Get();
                fTheta.GetValue(theta, point);

                // Weighted sum of long run mean and initial volatility
                double exp = Math.Exp(-fAlpha * t);
                volatility.Assign((1.0 - exp) * theta + exp * volatility);

                // Add stochastic part of log volatility
                if (fProcesses != null)
                {
                    Vector f = cache.Get();      // eigenvector value
                    Vector z = cache.GetClear(); // normal variable
                    Vector v = cache.GetClear(); // half variance of z

                    int n = GetDimension();
                    for (int i = 0; i < n; ++i)
                    {
                        double eigenvalue     = fEigenvectors[i].Eigenvalue;
                        double rootEigenvalue = Math.Sqrt(Math.Max(eigenvalue, 0.0));

                        // Get value from eigensurface
                        fEigenvectors[i].Eigenvector.GetValue(f, point);

                        z.AddProduct(rootEigenvalue, f * fProcesses[i].Path()[t]);
                        v.AddProduct(eigenvalue, f * f);
                    }

                    v.MultiplyBy(fAlpha != 0.0 ? 0.25 * (1.0 - exp * exp) / fAlpha : 0.5 * t);
                    volatility.MultiplyBy(VectorMath.Exp(z - v));
                }
            }
        }

        /// <summary>
        /// Set mean reversion rate and set mean reversion rate on processes.
        /// </summary>
        /// <remarks>Set to exactly zero if value is too close to zero.</remarks>
        protected void SetAlpha(double value)
        {
            fAlpha = Math.Abs(value) >= CalcUtils.MinReversionRate ? value : 0.0;

            if (fProcesses != null)
            {
                foreach (OrnsteinUhlenbeckProcess process in fProcesses)
                {
                    process.Reversion_Speed = fAlpha;
                }
            }
        }
    }

    /// <summary>
    /// Ornstein-Uhlenbeck process for evolution of implied caplet volatility surface.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Asset Price Volatility Ornstein Uhlenbeck Process")]
    public class AssetPriceVolOUProcess : OrnsteinUhlenbeckProcess
    {
    }

    /// <summary>
    /// Base class for PCA models on asset price volatility.
    /// </summary>
    [Serializable]
    public abstract class PCASpotProcessVolModel : PCAVolModel<AssetPriceVolSurface, ISpotProcessVol, AssetPriceVolOUProcess>
    {
        /// <summary>
        /// Get volatility at time t for tExpiry and moneyness = spot / strike.
        /// </summary>
        public void GetValue(Vector volatility, double t, Vector spot, Vector strike, double tExpiry)
        {
            using (var cache = Vector.CacheLike(volatility))
            {
                double timeToExpiry = Math.Max(tExpiry - t, CalcUtils.MinTime);

                Vector moneyness;
                if (strike == null || Object.ReferenceEquals(strike, spot))
                    moneyness = cache.Get(fTheta.AtmMoneyness());
                else
                    moneyness = cache.Get(VectorMath.Max(spot, CalcUtils.MinAssetPrice) / VectorMath.Max(strike, CalcUtils.MinAssetPrice));

                // Get initial (t = 0) volatility
                SpotProcessVol.SurfaceValue(volatility, fPriceFactor.GetSurface(), fPriceFactor.GetAtmVol(), fPriceFactor.GetSmile(), t, spot, strike, tExpiry);

                VolSurface.VectorPoint point = new VolSurface.VectorPoint() { Expiry = timeToExpiry, Moneyness = moneyness };
                EvolveVolatility(volatility, t, point);
            }
        }

        /// <summary>
        /// Set default parameter values.
        /// </summary>
        public override bool PopulateWithDefaults(MarketDataContainer marketData, ErrorList errors)
        {
            base.PopulateWithDefaults(marketData, errors);

            Reversion_Speed = 0.0;
            Historical_Surface.Surface.Assign(fPriceFactor.GetSurface());

            return true;
        }
    }

    /// <summary>
    /// PCA model of equity and commodity price volatility.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("PCA Asset Price Volatility Model")]
    public class PCAAssetPriceVolModel : PCASpotProcessVolModel, IAssetPriceVolModel
    {
    }

    /// <summary>
    /// PCA model of FX volatility.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("PCA FX Volatility Model")]
    public class PCAFXVolModel : PCASpotProcessVolModel, IFXVolModel
    {
        public override bool PopulateWithDefaults(MarketDataContainer marketData, ErrorList errors)
        {
            base.PopulateWithDefaults(marketData, errors);
            return fID[0] != fID[1]; // no warning if the currencies are the same
        }
    }

    /// <summary>
    /// Base class for PCA models of interest rate volatility.
    /// </summary>
    [Serializable]
    public abstract class PCAInterestVolModel<RiskClass> : PCAVolModel<InterestVolSurface, IInterestVol, RiskClass>
        where RiskClass : OrnsteinUhlenbeckProcess, new()
    {
        /// <summary>
        /// Get volatility at time t for tExpiry, tenor and moneyness = forwardRate - strikeRate.
        /// </summary>
        public void GetValue(Vector volatility, double t, Vector forwardRate, Vector strikeRate, double tExpiry, Vector tenor)
        {
            using (var cache = Vector.CacheLike(volatility))
            {
                double timeToExpiry = Math.Max(tExpiry - t, CalcUtils.MinTime);

                Vector moneyness;
                if (strikeRate == null || Object.ReferenceEquals(strikeRate, forwardRate))
                    moneyness = cache.Get(fTheta.AtmMoneyness());
                else
                    moneyness = cache.Get(forwardRate - strikeRate);

                // Get initial (t = 0) volatility
                fPriceFactor.GetVectorSurface()[moneyness][timeToExpiry][tenor].Get(volatility);

                VolSurface.VectorPoint point = new VolSurface.VectorPoint() { Tenor = tenor, Expiry = timeToExpiry, Moneyness = moneyness };
                EvolveVolatility(volatility, t, point);
            }
        }

        /// <summary>
        /// Set default model parameters.
        /// </summary>
        public override bool PopulateWithDefaults(MarketDataContainer marketData, ErrorList errors)
        {
            base.PopulateWithDefaults(marketData, errors);

            Reversion_Speed = 0.0;
            Historical_Surface.Surface.Assign(fPriceFactor.GetSurface());

            return true;
        }
    }

    /// <summary>
    /// PCA model of interest rate (caplet) volatility.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("PCA Interest Rate Volatility Model")]
    public class PCAInterestRateVolModel : PCAInterestVolModel<InterestRateVolOUProcess>, IInterestRateVolModel
    {
    }

    /// <summary>
    /// PCA model of interest yield (swaption) volatility.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("PCA Interest Yield Volatility Model")]
    public class PCAInterestYieldVolModel : PCAInterestVolModel<InterestYieldVolOUProcess>, IInterestYieldVolModel
    {
    }
}