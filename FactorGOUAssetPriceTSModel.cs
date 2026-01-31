/// <author>
/// Justin Chan
/// </author>
/// <owner>
/// Phil Koop
/// </owner>
/// <summary>
/// Geometric Ornstein-Uhlenbeck model with term structure of theta (long run mean) for FX rates and spot asset prices.
/// Based on Black-Karasinski model.
/// </summary>
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Geometric Ornstein-Uhlenbeck model with term structure of theta (long run mean) for FX rates and spot asset prices.
    /// </summary>
    /// <remarks>
    /// Suppose X(t) is the asset price, f(t) the forward price (either by input or by covered parity), then
    /// dlog(X(t)) = alpha * [log(theta(t)) -log(X(t))] * dt + sigma * dW(t)
    /// under constraint E[X(t)] = f(t) and initial condition X(0) = current spot price.
    /// Note this implementation actually doesn't involve theta(t) since it's written as a function of f(t)
    /// by the above constraint.
    /// </remarks>
    [Serializable, System.ComponentModel.DisplayName("GOU Asset Price Term Structure Model")]
    public class GOUAssetPriceTSModel : AssetPriceModel
    {
        [NonSerialized]
        public AssetPriceOUProcess fProcess = null;

        #region Properties Support

        private double          fAlpha                 = 0.0;
        private double          fSigma                 = 0.0;
        private DoubleCurveFE   fForwardPrice          = new DoubleCurveFE();

        #endregion

        private double          fSigma2                = 0.0;
        private double          fSigma2Over4alpha      = 0.0;  // = Sigma^2 / (4 * Alpha).

        [NonSerialized]
        private Vector          fInitialSpotPriceRatio = null;  // = X(0)/f(0), where X(0) is the spot price, and f(...) is the forward curve.  

        /// <summary>
        /// Initializes a new instance of the GOUAssetPriceTSModel class.
        /// </summary>
        public GOUAssetPriceTSModel()
        {
            // Initialize common values
            Use_Forward_For_Spot = YesNo.No;
        }

        /// <summary>
        /// Mean Reversion Speed Alpha.
        /// </summary>
        public double        Alpha                 
        { 
            get 
            { 
                return fAlpha; 
            }         
            
            set 
            {
                if (Math.Abs(value) >= CalcUtils.MinReversionRate)
                {
                    fAlpha = value;
                }
                else
                {
                    fAlpha = 0.0;
                }

                if (fProcess != null)
                    fProcess.Reversion_Speed = fAlpha;  // Also set the risk factor parameter
            } 
        }

        /// <summary>
        /// Instantaneous volatility Sigma.
        /// </summary>
        public double        Sigma                 
        { 
            get 
            {
                return fSigma; 
            }         
            
            set 
            {
                System.Diagnostics.Debug.Assert(value >= 0, string.Format("Attempt to set negative volatility for {0} {1}.", fID, Property.DisplayName(GetType())));

                fSigma      = Math.Max(value, 0.0);
            } 
        }

        /// <summary>
        /// Only useful when Risk_Neutral == No. At time zero, Yes for the model outputing Forward_Price[0.0]; No for outputing PriceFactor.Spot.
        /// </summary>
        /// <remarks>
        /// If Risk_Neutral is No and Use_Forward_For_Spot is Yes, then the time zero spot price is the zero point of the Forward_Price curve.
        /// Otherwise, the time zero spot price is always PriceFactor.Spot (i.e., the value in the market data).
        /// </remarks>
        public YesNo         Use_Forward_For_Spot   
        {
            get; set;
        }

        /// <summary>
        /// Forward price curve used when Risk_Neutral is set to No.
        /// </summary>
        public DoubleCurveFE Forward_Price          
        {
            get { return fForwardPrice;     } set { fForwardPrice.Assign(value); }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (GOUAssetPriceTSModel)to;

            // Properties
            obj.Alpha = this.Alpha;
            obj.Sigma = this.Sigma;
            obj.Use_Forward_For_Spot = this.Use_Forward_For_Spot;
            obj.Forward_Price = this.Forward_Price;

            // Fields
            obj.fSigma2 = this.fSigma2;
            obj.fSigma2Over4alpha = this.fSigma2Over4alpha;
            if (this.fInitialSpotPriceRatio != null)
            {
                obj.EnsureInitialSpotPriceRatio(this.fInitialSpotPriceRatio.Count);
                obj.fInitialSpotPriceRatio.Assign(this.fInitialSpotPriceRatio);
            }
        }

        /// <summary>
        /// Validate the factor model parameters.
        /// </summary>
        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);

            if (fForwardPrice.Count <= 0)
            {
                errors.Add(ErrorLevel.Error, string.Format("Forward price curve for {0} needs to be populated.", GetKey()));
            }
            else
            {
                foreach (float price in fForwardPrice.Y)
                {
                    if (price <= 0.0)
                    {
                        errors.Add(ErrorLevel.Error, string.Format("All entries for forward price curve for {0} must be positive.", GetKey()));
                        break;
                    }
                }
            }

            if (fAlpha <= 0.0)
                errors.Add(ErrorLevel.Warning, string.Format("Mean reversion speed Alpha for {0} is non-positive.", GetKey()));
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            fProcess                 = riskFactors.Register<AssetPriceOUProcess>(fID);
            fProcess.Reversion_Speed = fAlpha;
        }

        /// <summary>
        /// Clear any caches and prepare for calculation.
        /// </summary>
        public override void Prepare(PriceFactorList factors)
        {
            base.Prepare(factors);
            fSigma2                = fSigma * fSigma;
            fSigma2Over4alpha      = fAlpha != 0.0 ? fSigma2 / (4.0 * fAlpha) : 0.0;

            // fInitialSpotPriceRatio is related to Use_Forward_For_Spot
            EnsureInitialSpotPriceRatio(factors.NumScenarios);
            GetSpotPrice(fInitialSpotPriceRatio);
            fInitialSpotPriceRatio.MultiplyBy(1.0 / fForwardPrice[0.0]);
        }

        /// <summary>
        /// Return the value of the path at time t.
        /// </summary>
        public override void GetValue(Vector vout, double t)
        {
            if (t <= 0.0)
            {
                GetSpotPrice(vout);
            }
            else
            {
                using (var cache = Vector.CacheLike(vout))
                {
                    double exp          = Math.Exp(-fAlpha * t);
                    double variance     = CalculateOUProcessVariance(t); // When Risk_Neutral == No, simulation is done conditional on time zero.
                    double forwardPrice = fForwardPrice[t];            
                            
                    // X(t) = f(t) * [X(0)/f(0)]^(exp(-alpha * t)) * exp{-[sigma^2/(4 * alpha) * (1- exp(-2 * alpha * t))] + sigma * Y(t)}
                    // where X(0)/f(0) is fInitialSpotPriceRatio, f(t) = forward price, Y(t) = standard OU process.
                    // Intuitively X(t) = (target forward price) * (decaying away initial condition) * Exp{(lognormal convexity adjustment) + (driving process)}
                    vout.Assign(forwardPrice * VectorMath.Exp(-variance + fSigma * fProcess.Path()[t]));

                    double ispr;
                    if (!fInitialSpotPriceRatio.AllElementsTheSame(out ispr) || ispr != 1.0)
                        vout.MultiplyBy(VectorMath.Pow(fInitialSpotPriceRatio, exp));
                }
            }
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }

        /// <summary>
        /// Ensures that fInitialSpotPriceRatio is allocated.
        /// </summary>
        protected void EnsureInitialSpotPriceRatio(int numScenarios)
        {
            if (fInitialSpotPriceRatio == null || fInitialSpotPriceRatio.Count != numScenarios)
                fInitialSpotPriceRatio = Vector.Create(numScenarios);
        }

        /// <summary>
        /// Gets the time zero spot price.
        /// </summary>
        /// <remark>
        /// If Risk_Neutral is No and Use_Forward_For_Spot is Yes, then the time zero spot price is the zero point of the Forward_Price curve.
        /// Otherwise, the time zero spot price is always PriceFactor.Spot (i.e., the value in the market data).
        /// </remark>
        private void GetSpotPrice(Vector vout)
        {
            if (Use_Forward_For_Spot == YesNo.Yes)
                vout.Assign(fForwardPrice[0.0]);
            else
                vout.Assign(fPriceFactor.GetQuotedSpotPrice());
        }

        /// <summary>
        /// Calculates the variance of an OU process with reversion speed alpha and volatility sigma at time t conditional on time s.
        /// </summary>
        /// <param name="dt">The time interval (t - s).</param>
        /// <returns>The variance.</returns>
        /// <remarks>
        /// The variance at time t of a standard OU process
        /// dY = -alpha * Y * dt + sigma * dW(t)
        /// conditional on some time s is given by
        /// (Sigma^2 / (4 * alpha)) * (1 - Exp(-2 * alpha * (t - s))),
        /// where dt = t - s.
        /// </remarks>
        private double CalculateOUProcessVariance(double dt)
        {
            double exp = Math.Exp(-2.0 * fAlpha * dt);
            return fAlpha != 0.0 ? fSigma2Over4alpha * (1.0 - exp) : 0.5 * fSigma2 * dt;
        }
    }
}