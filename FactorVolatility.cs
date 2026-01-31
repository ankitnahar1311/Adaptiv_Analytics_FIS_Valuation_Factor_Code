/// <author>
/// Phil Koop, Alastair Wilkins
/// </author>
/// <owner>
/// Alastair Wilkins
/// </owner>
/// <summary>
/// One-factor models for volatility price factors.
/// </summary>
using System;
using System.Globalization;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    public enum BlendMethod
    {
        Drift_To_Blend, Log_Drift_To_Blend
    }

    /// <summary>
    /// Static functions used to calculate evolved volatility.
    /// </summary>
    public static class SimpleVolModelHelper
    {
        /// <summary>
        /// Calculate volatility at time t from initial volatility that is passed in.
        /// </summary>
        public static void EvolveVolatility(ref double volatility, double volOfVol, double reversionSpeed, double longRunMean, double t, BlendMethod blendMethod, double processValue)
        {
            if (t <= 0.0)
                return;

            double drift;

            if (reversionSpeed == 0.0)
            {
                drift = -0.5 * volOfVol * volOfVol * t;
            }
            else
            {
                double exp = Math.Exp(-reversionSpeed * t);

                if (blendMethod == BlendMethod.Drift_To_Blend)
                {
                    drift = -0.25 * volOfVol * volOfVol * (1.0 - exp * exp) / reversionSpeed;
                    // Weighted sum of long run mean and initial volatility
                    volatility = (1.0 - exp) * longRunMean + volatility * exp;
                }
                else
                {
                    // zeta is long run mean of log volatility
                    double zeta = Math.Log(longRunMean) - 0.25 * volOfVol * volOfVol / reversionSpeed;
                    // Weighted sum of long run mean and initial log volatility
                    drift = zeta * (1.0 - exp) + Math.Log(volatility) * exp;
                    volatility = 1.0;
                }
            }

            volatility *= Math.Exp(drift + volOfVol * processValue);
        }

        /// <summary>
        /// Calculate volatility at time t from initial volatility that is passed in.
        /// </summary>
        public static void EvolveVolatility(Vector volatility, double volOfVol, double reversionSpeed, Vector longRunMean, double t, BlendMethod blendMethod, Vector processValue)
        {
            if (t <= 0.0)
                return;

            double exp = Math.Exp(-reversionSpeed * t);

            using (var cache = Vector.CacheLike(volatility))
            {
                Vector drift = cache.Get();
                if (reversionSpeed == 0.0)
                {
                    drift.Assign(-0.5 * volOfVol * volOfVol * t);
                }
                else
                {
                    if (blendMethod == BlendMethod.Drift_To_Blend)
                    {
                        drift.Assign(-0.25 * volOfVol * volOfVol * (1.0 - exp * exp) / reversionSpeed);
                        // Weighted sum of long run mean and initial volatility
                        volatility.Assign((1.0 - exp) * longRunMean + volatility * exp);
                    }
                    else
                    {
                        // Long run mean of log volatility
                        drift.Assign(VectorMath.Log(longRunMean) - 0.25 * volOfVol * volOfVol / reversionSpeed);
                        // Weighted sum of long run mean and initial log volatility
                        drift.Assign(drift * (1.0 - exp) + VectorMath.Log(volatility) * exp);
                        volatility.Assign(1.0);
                    }
                }

                volatility.MultiplyBy(VectorMath.Exp(drift + volOfVol * processValue));
            }
        }
    }

    /// <summary>
    /// Volatility surface class for use in generic price factor model and calibration classes.
    /// </summary>
    [Serializable]
    public abstract class VolSurface : IStringConverter, ICloneable
    {
        public Surface Surface
        {
            get; set;
        }

        /// <summary>
        /// Deep copy.
        /// </summary>
        virtual public void CopyTo(VolSurface other)
        {
            if (Surface == null)
            {
                other.Surface = null;
                return;
            }

            if (other.Surface == null)
                other.Surface = new Surface(this.Surface);
            else
                other.Surface.Assign(this.Surface);
        }

        /// <summary>
        /// Get surface value at point.
        /// </summary>
        public abstract double GetValue(Point point);

        /// <summary>
        /// Get vector of surface values.
        /// </summary>
        public abstract void GetValue(Vector value, VectorPoint point);

        /// <summary>
        /// Set surface value at point.
        /// </summary>
        public abstract void SetValue(Point point, double value);

        /// <summary>
        /// Construct point from surface arguments.
        /// </summary>
        public abstract Point PointFromArgs(double[] args);

        /// <summary>
        /// Parse comma-separated items in point string and construct point.
        /// </summary>
        public abstract Point PointFromString(string pointString);

        /// <summary>
        /// At-the-money moneyness value.
        /// </summary>
        public abstract double AtmMoneyness();

        /// <summary>
        /// Return a deep copy of the surface.
        /// </summary>
        public abstract object Clone();

        /// <summary>
        /// Construct from string representation.
        /// </summary>
        public void FromString(string value)
        {
            Surface.FromString(value);
        }

        /// <summary>
        /// Return string representation.
        /// </summary>
        /// <returns></returns>
        public override string ToString()
        {
            return Surface.ToString();
        }

        /// <summary>
        /// A point on the volatility surface.
        /// </summary>
        public struct Point
        {
            public double Expiry; // time to expiry
            public double Tenor;
            public double Moneyness;

            /// <summary>
            /// Distance measure between two given points.
            /// </summary>
            public static double Distance(Point point1, Point point2)
            {
                return Math.Sqrt(CalcUtils.Sqr(point1.Moneyness - point2.Moneyness) + CalcUtils.Sqr(point1.Expiry - point2.Expiry) + CalcUtils.Sqr(point1.Tenor - point2.Tenor));
            }

            public override string ToString()
            {
                // Moneyness, Expiry, Term.
                return Moneyness + "," + Period.ValueToTerm(Expiry).ToString() + "," + Period.ValueToTerm(Tenor).ToString();
            }
        }

        /// <summary>
        /// Vector of points on the volatility surface with same time to expiry and tenor.
        /// </summary>
        public struct VectorPoint
        {
            public double Expiry; // time to expiry
            public Vector Tenor;
            public Vector Moneyness;
        }
    }

    /// <summary>
    /// Two-dimensional volatility surface for equity, commodity and FX prices.
    /// </summary>
    /// <remarks>Tenor component of Point is not used.</remarks>
    [Serializable]
    public class AssetPriceVolSurface : VolSurface
    {
        public AssetPriceVolSurface()
        {
            Surface = new Surface(2, ExtrapolationMethod.Flat);
        }

        /// <summary>
        /// Get surface value at point.
        /// </summary>
        public override double GetValue(Point point)
        {
            return Surface[point.Moneyness][point.Expiry].Get();
        }

        /// <summary>
        /// Get vector of surface values.
        /// </summary>
        public override void GetValue(Vector value, VectorPoint point)
        {
            Surface[point.Moneyness][point.Expiry].Get(value);
        }

        /// <summary>
        /// Set surface value at point.
        /// </summary>
        public override void SetValue(Point point, double value)
        {
            Surface.SetValue(new double[] { point.Moneyness, point.Expiry }, value);
        }

        /// <summary>
        /// Construct point from surface arguments.
        /// </summary>
        public override Point PointFromArgs(double[] args)
        {
            return new Point() { Moneyness = args[0], Expiry = args[1] };
        }

        /// <summary>
        /// Parse comma-separated items in point string and construct point.
        /// </summary>
        public override Point PointFromString(string pointString)
        {
            string[] parts = pointString.Split(new char[] { ',' });

            Point point     = new Point();
            if (parts.Length > 1)
            {
                point.Moneyness = CalcUtils.ParsePoint(parts[0]);
                point.Expiry = CalcUtils.ParsePoint(parts[1]);
            }
            else
            {
                point.Moneyness = AtmMoneyness();
                point.Expiry = CalcUtils.ParsePoint(parts[0]);
            }
            return point;
        }

        /// <summary>
        /// At-the-money moneyness value.
        /// </summary>
        public override double AtmMoneyness()
        {
            return 1.0;
        }

        /// <summary>
        /// Return a deep copy of this surface. 
        /// </summary>
        public override object Clone()
        {
            var clone = new AssetPriceVolSurface();
            this.CopyTo(clone);
            return clone;
        }
    }

    /// <summary>
    /// Three-dimensional volatility with arguments (moneyness, expiry, tenor).
    /// </summary>
    [Serializable]
    public abstract class VolSurface3d : VolSurface
    {
        protected VolSurface3d()
        {
            Surface = new Surface(3, ExtrapolationMethod.Flat);
        }

        /// <summary>
        /// Get surface value at point.
        /// </summary>
        public override double GetValue(Point point)
        {
            return Surface[point.Moneyness][point.Expiry][point.Tenor].Get();
        }

        /// <summary>
        /// Get vector of surface values.
        /// </summary>
        public override void GetValue(Vector value, VectorPoint point)
        {
            Surface[point.Moneyness][point.Expiry][point.Tenor].Get(value);
        }

        /// <summary>
        /// Set surface value at point.
        /// </summary>
        public override void SetValue(Point point, double value)
        {
            Surface.SetValue(new double[] { point.Moneyness, point.Expiry, point.Tenor }, value);
        }

        /// <summary>
        /// Construct point from surface arguments.
        /// </summary>
        public override Point PointFromArgs(double[] args)
        {
            return new Point() { Moneyness = args[0], Expiry = args[1], Tenor = args[2] };
        }

        /// <summary>
        /// Parse comma-separated items in point string and construct point.
        /// </summary>
        public override Point PointFromString(string pointString)
        {
            string[] parts = pointString.Split(new char[] { ',' });

            Point point     = new Point();
            if (parts.Length > 2)
            {
                point.Moneyness = CalcUtils.ParsePoint(parts[0]);
                point.Expiry    = CalcUtils.ParsePoint(parts[1]);
                point.Tenor     = CalcUtils.ParsePoint(parts[2]);
            }
            else
            {
                point.Moneyness = AtmMoneyness();
                point.Expiry    = CalcUtils.ParsePoint(parts[0]);
                point.Tenor     = CalcUtils.ParsePoint(parts[1]);
            }
            return point;
        }
    }

    /// <summary>
    /// Three-dimensional volatility surface for interest rates.
    /// </summary>
    [Serializable]
    public class InterestVolSurface : VolSurface3d
    {
        /// <summary>
        /// At-the-money moneyness value.
        /// </summary>
        public override double AtmMoneyness()
        {
            return 0.0;
        }

        /// <summary>
        /// Return a deep copy of this surface. 
        /// </summary>
        public override object Clone()
        {
            var clone = new InterestVolSurface();
            this.CopyTo(clone);
            return clone;
        }
    }

    /// <summary>
    /// Three-dimensional volatility surface for price index.
    /// </summary>
    [Serializable]
    public class PriceIndexVolSurface : VolSurface3d
    {
        /// <summary>
        /// At-the-money moneyness value.
        /// </summary>
        public override double AtmMoneyness()
        {
            return 1.0;
        }

        /// <summary>
        /// Return a deep copy of this surface. 
        /// </summary>
        public override object Clone()
        {
            var clone = new PriceIndexVolSurface();
            this.CopyTo(clone);
            return clone;
        }
    }

    /// <summary>
    /// Three-dimensional volatility surface for forward prices.
    /// </summary>
    [Serializable]
    public class ForwardPriceVolSurface : VolSurface
    {
        public ForwardPriceVolSurface()
        {
            Surface = new Surface(3, ExtrapolationMethod.Flat);
        }

        /// <summary>
        /// Get surface value at point.
        /// </summary>
        public override double GetValue(Point point)
        {
            return Surface[point.Tenor][point.Expiry][point.Moneyness].Get();
        }

        /// <summary>
        /// Get vector of surface values.
        /// </summary>
        public override void GetValue(Vector value, VectorPoint point)
        {
            double scalarVal;

            if (point.Tenor.AllElementsTheSame(out scalarVal))
            {
                Surface[scalarVal][point.Expiry][point.Moneyness].Get(value);
            }
            else
            {
                Surface[point.Tenor][point.Expiry][point.Moneyness].Get(value);
            }
        }

        /// <summary>
        /// Set surface value at point.
        /// </summary>
        public override void SetValue(Point point, double value)
        {
            Surface.SetValue(new double[] { point.Tenor, point.Expiry, point.Moneyness }, value);
        }

        /// <summary>
        /// Construct point from surface arguments.
        /// </summary>
        public override Point PointFromArgs(double[] args)
        {
            return new Point() { Tenor = args[0], Expiry = args[1], Moneyness = args[2] };
        }

        /// <summary>
        /// Parse comma-separated items in point string and construct point.
        /// </summary>
        public override Point PointFromString(string pointString)
        {
            string[] parts = pointString.Split(new char[] { ',' });

            Point point     = new Point();
            point.Tenor     = CalcUtils.ParsePoint(parts[0]);
            point.Expiry    = parts.Length > 1 ? CalcUtils.ParsePoint(parts[1]) : 0.0;
            point.Moneyness = parts.Length > 2 ? CalcUtils.ParsePoint(parts[2]) : AtmMoneyness();

            return point;
        }

        /// <summary>
        /// At-the-money moneyness value.
        /// </summary>
        public override double AtmMoneyness()
        {
            return 1.0;
        }
        
        /// <summary>
        /// Return a deep copy of this surface. 
        /// </summary>
        public override object Clone()
        {
            var clone = new ForwardPriceVolSurface();
            this.CopyTo(clone);
            return clone;
        }
    }

    /// <summary>
    /// Generic base class for one-factor models of volatility.
    /// </summary>
    [Serializable]
    public abstract class SimpleVolModel<SurfaceClass, PriceClass, RiskClass> : GenericModel<PriceClass>
        where SurfaceClass : VolSurface, new()
        where PriceClass : class, IPriceFactor
        where RiskClass : OrnsteinUhlenbeckProcess, new()
    {
        protected double fSigma = 0.0; // Volatility of volatility
        protected double fAlpha = 0.0; // Mean reversion speed
        protected SurfaceClass fTheta = new SurfaceClass(); // Long-run mean of volatility
        [NonSerialized]
        protected RiskClass fProcess = null;

        public double Vol_of_Vol
        {
            get { return fSigma; } set { fSigma = Math.Max(value, 0.0); }
        }

        public double Reversion_Speed
        {
            get { return fAlpha; } set { SetAlpha(value); }
        }

        public BlendMethod Blend_Method
        {
            get; set;
        }

        public SurfaceClass Theta()
        {
            return fTheta;
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            fProcess = riskFactors.Register<RiskClass>(fID);
            fProcess.Reversion_Speed = fAlpha;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (SimpleVolModel<SurfaceClass, PriceClass, RiskClass>)to;

            // Properties
            obj.Vol_of_Vol = this.Vol_of_Vol;
            obj.Reversion_Speed = this.Reversion_Speed;
            obj.Blend_Method = this.Blend_Method;

            // Fields
            this.fTheta.CopyTo(obj.Theta());
        }

        /// <summary>
        /// Volatility surface at base valuation date.
        /// </summary>
        public abstract Surface InitialSurface();

        /// <summary>
        /// Set default model parameters.
        /// </summary>
        public override bool PopulateWithDefaults(MarketDataContainer marketData, ErrorList errors)
        {
            base.PopulateWithDefaults(marketData, errors);

            Vol_of_Vol      = 0.0;
            Reversion_Speed = 0.0;
            fTheta.Surface.Assign(InitialSurface());

            return true;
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
                Vector longRunMean = cache.Get();
                fTheta.GetValue(longRunMean, point);

                Vector processValue = cache.GetClear();
                if (fProcess != null)
                    fProcess.Path().GetValue(processValue, t);

                SimpleVolModelHelper.EvolveVolatility(volatility, Vol_of_Vol, Reversion_Speed, longRunMean, t, Blend_Method, processValue);
            }
        }

        /// <summary>
        /// Set mean reversion rate and set mean reversion rate on processes.
        /// </summary>
        /// <remarks>Set to exactly zero if value is too close to zero.</remarks>
        protected void SetAlpha(double value)
        {
            fAlpha = Math.Abs(value) >= CalcUtils.MinReversionRate ? value : 0.0;

            if (fProcess != null)
                fProcess.Reversion_Speed = fAlpha;
        }
    }

    /// <summary>
    /// Base class for one-factor models of asset price volatility.
    /// </summary>
    [Serializable]
    public abstract class SimpleSpotProcessVolModel : SimpleVolModel<AssetPriceVolSurface, ISpotProcessVol, OrnsteinUhlenbeckProcess>
    {
        protected RateCurve fHistoricalAtmVol = new RateCurve();
        protected DoubleCurveGeneral fHistoricalSmile = new DoubleCurveGeneral();

        public Surface Historical_Surface
        {
            get { return fTheta.Surface;    } set { fTheta.Surface.Assign(value);    }
        }

        public RateCurve Historical_ATM_Vol
        {
            get { return fHistoricalAtmVol; } set { fHistoricalAtmVol.Assign(value); }
        }

        public DoubleCurveGeneral Historical_Smile
        {
            get { return fHistoricalSmile;  } set { fHistoricalSmile.Assign(value);  }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (SimpleSpotProcessVolModel)to;

            // Properties
            obj.Historical_Surface = this.Historical_Surface;
            obj.Historical_ATM_Vol = this.Historical_ATM_Vol;
            obj.Historical_Smile = this.Historical_Smile;

            // Fields
        }

        /// <summary>
        /// Get volatility at time t for tExpiry and moneyness = spot / strike.
        /// </summary>
        public virtual void GetValue(Vector volatility, double t, Vector spot, Vector strike, double tExpiry)
        {
            SpotProcessVol.SurfaceValue(volatility, fPriceFactor.GetSurface(), fPriceFactor.GetAtmVol(), fPriceFactor.GetSmile(), t, spot, strike, tExpiry);
            if (t <= 0.0)
                return;

            using (var cache = Vector.CacheLike(volatility))
            {
                Vector longRunMean = cache.Get();
                SpotProcessVol.SurfaceValue(longRunMean, Historical_Surface, Historical_ATM_Vol, Historical_Smile, t, spot, strike, tExpiry);

                Vector processValue = cache.GetClear();
                if (fProcess != null)
                    fProcess.Path().GetValue(processValue, t);

                SimpleVolModelHelper.EvolveVolatility(volatility, Vol_of_Vol, Reversion_Speed, longRunMean, t, Blend_Method, processValue);
            }
        }

        /// <summary>
        /// Volatility surface at base valuation date.
        /// </summary>
        public override Surface InitialSurface()
        {
            return fPriceFactor.GetSurface();
        }
    }

    /// <summary>
    /// One-factor model of equity and commodity price volatility.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Simple Asset Price Volatility Model")]
    public class SimpleAssetPriceVolModel : SimpleSpotProcessVolModel, IAssetPriceVolModel
    {
        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }
    }

    /// <summary>
    /// One-factor model of FX volatility.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Simple FX Volatility Model")]
    public class SimpleFXVolModel : SimpleSpotProcessVolModel, IFXVolModel
    {
        public override bool PopulateWithDefaults(MarketDataContainer marketData, ErrorList errors)
        {
            base.PopulateWithDefaults(marketData, errors);
            return fID[0] != fID[1]; // no warning if the currencies are the same
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }
    }

    /// <summary>
    /// Base class for one-factor models of interest rate volatility.
    /// </summary>
    [Serializable]
    public abstract class SimpleInterestVolModel<RiskClass> : SimpleVolModel<InterestVolSurface, IInterestVol, RiskClass>
        where RiskClass : OrnsteinUhlenbeckProcess, new()
    {
        public Surface Historical_Surface
        {
            get { return fTheta.Surface; } set { fTheta.Surface.Assign(value); }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (SimpleInterestVolModel<RiskClass>)to;

            // Properties
            obj.Historical_Surface = this.Historical_Surface;

            // Fields
        }

        /// <summary>
        /// Get volatility at time t for tExpiry, tenor and moneyness = forward - strike.
        /// </summary>
        public void GetValue(Vector volatility, double t, Vector forward, Vector strike, double tExpiry, Vector tenor)
        {
            using (var cache = Vector.CacheLike(volatility))
            {
                double timeToExpiry = Math.Max(tExpiry - t, CalcUtils.MinTime);

                Vector moneyness;
                if (strike == null || Object.ReferenceEquals(strike, forward))
                    moneyness = cache.Get(fTheta.AtmMoneyness());
                else
                    moneyness = cache.Get(forward - strike);

                fPriceFactor.GetVectorSurface()[moneyness][timeToExpiry][tenor].Get(volatility);
                VolSurface.VectorPoint point = new VolSurface.VectorPoint() { Tenor = tenor, Expiry = timeToExpiry, Moneyness = moneyness };
                EvolveVolatility(volatility, t, point);
            }
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }

        /// <summary>
        /// Volatility surface at base valuation date.
        /// </summary>
        public override Surface InitialSurface()
        {
            return fPriceFactor.GetSurface();
        }
    }

    /// <summary>
    /// Ornstein-Uhlenbeck process for evolution of implied caplet volatility.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Interest Rate Volatility Ornstein Uhlenbeck Process")]
    public class InterestRateVolOUProcess : OrnsteinUhlenbeckProcess
    {
    }

    /// <summary>
    /// One-factor model of interest rate (caplet) volatility.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Simple Interest Rate Volatility Model")]
    public class SimpleInterestRateVolModel : SimpleInterestVolModel<InterestRateVolOUProcess>, IInterestRateVolModel
    {
    }

    /// <summary>
    /// Ornstein-Uhlenbeck process for evolution of implied swaption volatility.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Interest Yield Volatility Ornstein Uhlenbeck Process")]
    public class InterestYieldVolOUProcess : OrnsteinUhlenbeckProcess
    {
    }

    /// <summary>
    /// One-factor model of interest yield (swaption) volatility.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Simple Interest Yield Volatility Model")]
    public class SimpleInterestYieldVolModel : SimpleInterestVolModel<InterestYieldVolOUProcess>, IInterestYieldVolModel
    {
    }

    /// <summary>
    /// Ornstein-Uhlenbeck process for evolution of price index volatility.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Price Index Volatility Process")]
    public class PriceIndexVolatilityProcess : OrnsteinUhlenbeckProcess
    {
    }

    /// <summary>
    /// One-factor model of price index volatility.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Price Index Volatility Model")]
    public class SimplePriceIndexVolatilityModel : SimpleVolModel<PriceIndexVolSurface, IPriceIndexVolatility, PriceIndexVolatilityProcess>, IPriceIndexVol
    {
        public Surface Historical_Surface
        {
            get { return fTheta.Surface; } set { fTheta.Surface.Assign(value); }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (SimplePriceIndexVolatilityModel)to;

            // Properties
            obj.Historical_Surface = this.Historical_Surface;

            // Fields
        }

        /// <summary>
        /// Get volatility at time t for given expiry, tenor and moneyness = growth / strike.
        /// </summary>
        public void GetValue(Vector volatility, double t, Vector growth, Vector strike, double expiry, double tenor)
        {
            double effectiveTenor = Math.Min(tenor, expiry);
            if (effectiveTenor <= 0.0)
            {
                volatility.Clear();
                return;
            }

            using (var cache = Vector.CacheLike(volatility))
            {
                Vector moneyness = null;
                if (strike == null || Object.ReferenceEquals(strike, growth))
                    moneyness = cache.Get(fTheta.AtmMoneyness());
                else
                    moneyness = cache.Get(growth / VectorMath.Max(strike, CalcUtils.SMALL));

                fPriceFactor.GetSurface()[moneyness][expiry][effectiveTenor].Get(volatility);
                VolSurface.VectorPoint point = new VolSurface.VectorPoint() { Expiry = expiry, Tenor = cache.Get(effectiveTenor), Moneyness = moneyness };
                EvolveVolatility(volatility, t, point);
            }
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }

        /// <summary>
        /// Volatility surface at base valuation date.
        /// </summary>
        public override Surface InitialSurface()
        {
            return fPriceFactor.GetSurface();
        }
    }

    /// <summary>
    /// Ornstein-Uhlenbeck process for evolution of forward price volatility.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Forward Price Volatility Process")]
    public class ForwardPriceVolProcess : OrnsteinUhlenbeckProcess
    {
    }

    /// <summary>
    /// One-factor model of forward price volatility.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Forward Price Volatility Model")]
    public class SimpleForwardPriceVolatilityModel : SimpleVolModel<ForwardPriceVolSurface, IForwardPriceVol, ForwardPriceVolProcess>, IForwardPriceVolModel
    {
        public Surface Mean_Surface
        {
            get { return fTheta.Surface; } set { fTheta.Surface.Assign(value); }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (SimpleForwardPriceVolatilityModel)to;

            // Properties
            obj.Mean_Surface = this.Mean_Surface;

            // Fields
        }

        /// <summary>
        /// Get volatility at time t for given time to sample date, time to price date and moneyness.
        /// </summary>
        public void GetValue(Vector volatility, double t, double tSample, double tPrice, Vector moneyness)
        {
            tSample = Math.Min(tSample, tPrice); // if sample date is later that price date, then it fixed on the price date

            if (tSample < t)
            {
                // Option has expired
                volatility.Clear();
                return;
            }

            double expiry = tSample - t;
            double tenor  = tPrice - t;
            fPriceFactor.GetSurface()[tenor][expiry][moneyness].Get(volatility);
            using (var cache = Vector.CacheLike(volatility))
            {
                VolSurface.VectorPoint point = new VolSurface.VectorPoint() { Expiry = expiry, Tenor = cache.Get(tenor), Moneyness = moneyness };
                EvolveVolatility(volatility, t, point);
            }
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }

        /// <summary>
        /// Validate model parameters.
        /// </summary>
        public override void Validate(ErrorList errors)
        {
            ForwardPriceVol.Validate(Mean_Surface, errors, this);
        }

        /// <summary>
        /// Volatility surface at base valuation date.
        /// </summary>
        public override Surface InitialSurface()
        {
            return fPriceFactor.GetSurface();
        }
    }
}