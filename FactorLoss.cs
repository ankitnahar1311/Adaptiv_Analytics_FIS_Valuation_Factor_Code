// -----------------------------------------------------------------------------
// Name:        FactorLoss
// Author:      Phil Koop, SunGard
// Project:     Adaptiv Analytics
// Description: Price models for the expected and realized credit pool loss.
//
//------------------------------------------------------------------------------

using System;
using System.Collections;
using System.Collections.Generic;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    // ==============================================================================
    //                        GOUExpectedLossProcess
    // ==============================================================================
    [Serializable,
    System.ComponentModel.DisplayName("Geometric Ornstein Uhlenbeck Expected Loss Process")]
    public class GOUExpectedLossProcess : OrnsteinUhlenbeckProcess
    {
    }

    // ==============================================================================
    //                         GOUExpectedLossModel
    //
    // A 1-factor geometric Ornstein-Uhlenbeck model applied to expected loss rates.
    // ==============================================================================
    [Serializable,
    System.ComponentModel.DisplayName("Geometric Ornstein Uhlenbeck Expected Loss Model")]
    public class GOUExpectedLossModel : ExpectedLossModel
    {
        [NonSerialized]
        public OrnsteinUhlenbeckProcess Process = null;

        protected double fSigma = 0; // vol of loss rate
        protected double fAlpha = 0; // Mean-reversion speed
        protected DriftModel fDriftModel = DriftModel.Drift_To_Spot;
        protected BlendModel fBlendModel = BlendModel.No_Blend;
        protected RateCurve fTheta = new RateCurve();

        public enum DriftModel
        {
            Drift_To_Spot, Drift_To_Forward
        }

        public enum BlendModel
        {
            No_Blend, Log_Blend_Level, Blend_Level
        }

        public double Volatility
        {
            get { return fSigma;      } set { SetSigma(value);     }
        }

        public double Reversion_Speed
        {
            get { return fAlpha;      } set { SetAlpha(value);     }
        }

        public DriftModel Drift_Model
        {
            get { return fDriftModel; } set { fDriftModel = value; }
        }

        public BlendModel Blend_Model
        {
            get { return fBlendModel; } set { fBlendModel = value; }
        }

        public RateCurve Reversion_Level
        {
            get { return fTheta;      } set { fTheta.Assign(value);}
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (GOUExpectedLossModel)to;

            // Properties
            obj.Volatility = this.Volatility;
            obj.Reversion_Speed = this.Reversion_Speed;
            obj.Drift_Model = this.Drift_Model;
            obj.Blend_Model = this.Blend_Model;
            obj.Reversion_Level = this.Reversion_Level;

            // Fields
        }

        // ------------------------------------------------------------------------------
        // Attach risk factor processes to price model
        // ------------------------------------------------------------------------------
        public override void AttachProcesses(RiskFactorList RiskFactors)
        {
            Process = RiskFactors.Register<OrnsteinUhlenbeckProcess>(fID);
            Process.Reversion_Speed = fAlpha;
        }

        // ------------------------------------------------------------------------------
        // Return the vector of cumulative expected loss to time T for the tranche
        // detaching at D as seen from time t, as a fraction of pool size.
        // ------------------------------------------------------------------------------
        public override void GetValue(Vector vout, double t, double T, Vector D)
        {
            using (var cache = Vector.CacheLike(vout))
            {
                if (t <= 0)
                {
                    Vector lossRate_T = cache.Get();
                    fPriceFactor.GetLossRate()[T][D].Get(lossRate_T);
                    vout.Assign(D * (1.0 - VectorMath.Exp(lossRate_T * -T)));
                    return;
                }

                double tenor = Math.Max(CalcUtils.MinTime, T - t);
                double e_at = fAlpha != 0 ? Math.Exp(-fAlpha * t) : 1.0;

                Vector forwardRate = cache.Get();
                if (fDriftModel == DriftModel.Drift_To_Forward)
                {
                    Vector lossRate_T = cache.Get();
                    Vector lossRate_t = cache.Get();
                    fPriceFactor.GetLossRate()[T][D].Get(lossRate_T);
                    fPriceFactor.GetLossRate()[t][D].Get(lossRate_t);
                    forwardRate.Assign((lossRate_T * T - lossRate_t * t) / tenor);
                }
                else 
                    fPriceFactor.GetLossRate()[tenor][D].Get(forwardRate); // by default, drift to the spot loss rate

                if (fBlendModel != BlendModel.No_Blend)
                {
                    forwardRate.MultiplyBy(e_at);
                    forwardRate.Add((1.0 - e_at) * fTheta[D]);
                }

                Vector Zt = cache.Get();
                Process.Path().GetValue(Zt, t);
                Zt.MultiplyBy(fSigma);

                if (fBlendModel != BlendModel.Log_Blend_Level)
                {
                    double drift = -0.5 * fSigma * fSigma * (fAlpha != 0 ? 0.5 * (1 - e_at * e_at) / fAlpha : t);
                    Zt.Add(drift);
                }

                Zt.AssignExp(Zt);
                Zt.MultiplyBy(-tenor * forwardRate);
                Zt.AssignExp(Zt);
                vout.Assign(D - D * Zt);
            }
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }
        
        // ------------------------------------------------------------------------------
        // Description : Set reversion speed and update risk factor copies.
        // ------------------------------------------------------------------------------
        protected void SetAlpha(double Value)
        {
            if (Math.Abs(Value) >= CalcUtils.MinReversionRate)
            {
                fAlpha = Value;
            }
            else
            {
                fAlpha = 0;
            }

            if (Process != null) Process.Reversion_Speed = fAlpha;
        }

        //------------------------------------------------------------------------------
        // Description : Set volatility, enforcing >= 0.
        //------------------------------------------------------------------------------
        protected void SetSigma(double Value)
        {
            System.Diagnostics.Debug.Assert(Value >= 0, string.Format("Attempt to set negative volatility for {0} {1}.", fID, Property.DisplayName(GetType())));

            fSigma = Math.Max(Value, 0);
        }
    }

    // ==============================================================================
    //                         GPLRealizedLossModel
    //
    // A generalized Poisson model of portfolio loss due to Brigo, Pallavicini and
    // Torresetti. The model is described in the paper "Calibration of CDO Tranches
    // with the Dynamical Generalized-Poisson Loss Model", 2006. This implementation
    // is a simple case of the model with constant intensities and recovery rate,
    // and with the jump sizes alpha equal to their 1-based ordinal positions.
    // ==============================================================================
    [Serializable,
    System.ComponentModel.DisplayName("Generalized Poisson Realized Loss Model")]
    public class GPLRealizedLossModel : RealizedLossModel
    {
        [NonSerialized]
        public List<PoissonProcess> Processes = null;

        protected double fRecovery = 0;
        protected DoubleArray fIntensities = new DoubleArray();

        public Percentage Recovery
        {
            get { return fRecovery;    } set { fRecovery = value;          }
        }

        public TDoubleArray Intensities
        {
            get { return fIntensities; } set { fIntensities.Assign(value); }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (GPLRealizedLossModel)to;

            // Properties
            obj.Recovery = this.Recovery;
            obj.Intensities = this.Intensities;

            // Fields
        }

        // ------------------------------------------------------------------------------
        // Attach risk factor processes to price model
        // ------------------------------------------------------------------------------
        public override void AttachProcesses(RiskFactorList RiskFactors)
        {
            Processes = new List<PoissonProcess>(fIntensities.Count);
            for (int ii = 0; ii < fIntensities.Count; ii++)
            {
                PoissonProcess Process = RiskFactors.Register<PoissonProcess>(new string[] { fID.ToString(), Convert.ToString(ii + 1) });
                Process.Lambda = fIntensities[ii];
                Processes.Add(Process);
            }
        }

        // ------------------------------------------------------------------------------
        // Return the vector of cumulative realized losses to time t.
        // ------------------------------------------------------------------------------
        public override void GetValue(Vector vout, double t)
        {
            //foreach (int scenario in Parent.Scenarios())
            //     vout[scenario] = GetValue(t);
            using (var cache = Vector.CacheLike(vout))
            {
                Vector Zt = cache.Get();
                Zt.Clear();
                Vector X  = cache.Get();

                VectorEngine.For(0, Processes.Count, i =>
                {
                    Processes[i].Path().GetValue(X, t);
                    Zt.AddProduct((i + 1), VectorMath.Round(X));

                    return LoopAction.Continue;
                });

                int remainingSize = Math.Max(0, fPriceFactor.GetPoolSize() - fPriceFactor.GetRealizedDefaults());
                Zt.AssignMin(Zt, remainingSize);

                double oldLoss = (double)fPriceFactor.GetRealizedDefaults() * (1.0 - fPriceFactor.GetRealizedRecovery());
                vout.Assign((oldLoss / fPriceFactor.GetPoolSize()) + Zt * ((1.0 - fRecovery) / fPriceFactor.GetPoolSize()));
            }
        }
    }
}