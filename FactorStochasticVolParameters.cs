using System;
using System.ComponentModel;
using System.Linq;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Model parameters for <see cref="HestonAssetPriceModel"/>.
    /// </summary>
    [Serializable,
    DisplayName("Heston 1 Factor Asset Price Model Parameters")]
    public class HestonAssetPriceModelParameters : PriceFactor, IHestonModelParameters
    {
        /// <summary>
        /// Mean reversion speed for instantaneous variance.
        /// </summary>
        public double Variance_Reversion_Speed { get; set; }

        /// <summary>
        /// Mean reversion level for instantaneous variance.
        /// </summary>
        public double Variance_Reversion_Level { get; set; }

        /// <summary>
        /// Volatility for instantaneous variance.
        /// </summary>
        public double Variance_Vol { get; set; }

        /// <summary>
        /// Risk premium for instantaneous variance.
        /// </summary>
        public double Variance_Risk_Premium { get; set; }

        /// <summary>
        /// Correlation between the asset price and variance processes.
        /// </summary>
        public double Spot_Variance_Correlation { get; set; }

        /// <summary>
        /// Initial Variance.
        /// </summary>
        public double Initial_Variance { get; set; }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor target)
        {
            base.CopyTo(target);
            var obj = (HestonAssetPriceModelParameters)target;

            obj.Initial_Variance          = this.Initial_Variance;
            obj.Spot_Variance_Correlation = this.Spot_Variance_Correlation;
            obj.Variance_Reversion_Level  = this.Variance_Reversion_Level;
            obj.Variance_Reversion_Speed  = this.Variance_Reversion_Speed;
            obj.Variance_Risk_Premium     = this.Variance_Risk_Premium;
            obj.Variance_Vol              = this.Variance_Vol;
        }

        /// <inheritdoc />
        public override string[] GetPointIDs()
        {
            var labels = new GenericArray<string>();
            labels.AddRange(new string[] { "Initial_Variance", "Spot_Variance_Correlation", "Variance_Reversion_Level", "Variance_Reversion_Speed", "Variance_Risk_Premium", "Variance_Vol" });
            return labels.ToArray();
        }

        /// <inheritdoc />
        public override Vector[] PointValues(Func<Vector> alloc, double t)
        {
            var values = new GenericArray<Vector>();
            values.AddRange(DeterministicModelUtils.ConvertScalarCollectionToVectorArray(alloc, Initial_Variance, Spot_Variance_Correlation, Variance_Reversion_Level,
                                                                                         Variance_Reversion_Speed, Variance_Risk_Premium, Variance_Vol));
            return values.ToArray();
        }

        /// <inheritdoc />
        public override bool PopulateWithDefaults(MarketDataContainer marketData, ErrorList errors)
        {
            Initial_Variance          = 0.01;
            Variance_Reversion_Speed  = 0.1;
            Variance_Reversion_Level  = 0.01;
            Variance_Vol              = 0.1;
            Variance_Risk_Premium     = 0.0;
            Spot_Variance_Correlation = 0.0;

            return base.PopulateWithDefaults(marketData, errors);
        }

        /// <summary>
        /// Validate model parameters.
        /// </summary>
        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);

            if (Variance_Reversion_Speed <= 0.0)
                errors.Add(ErrorLevel.Error, string.Format("Variance_Reversion_Speed must be strictly positive for {0}.", GetKey()));

            if (Variance_Reversion_Level <= 0.0)
                errors.Add(ErrorLevel.Error, string.Format("Variance_Reversion_Level must be strictly positive for {0}.", GetKey()));

            if (Variance_Vol <= 0.0)
                errors.Add(ErrorLevel.Error, string.Format("Variance_Vol must be strictly positive for {0}.", GetKey()));

            if (Variance_Risk_Premium < 0.0)
                errors.Add(ErrorLevel.Error, string.Format("Vol_Risk_Premium must be positive for {0}.", GetKey()));

            if (Initial_Variance <= 0.0)
                errors.Add(ErrorLevel.Error, string.Format("Initial_Variance must be strictly positive for {0}.", GetKey()));

            if (Spot_Variance_Correlation < -1.0 || Spot_Variance_Correlation > 1.0)
                errors.Add(ErrorLevel.Error, string.Format("Spot_Variance_Correlation must be between -1.0 and 1.0 for {0}.", GetKey()));
        }

        /// <summary>
        /// Returns the pricefactor from <paramref name="priceFactors"/> that the associated model is being used to evolve.
        /// </summary>
        public IAssetPrice GetPriceFactorToEvolve(PriceFactorList priceFactors)
        {
            var finder = CalibrationConfig.FindFactorsForModels(priceFactors);
            PriceFactor result = finder.FindFactorForFactorTypeAndId(typeof(HestonAssetPriceModelImplied), fID);

            if (result == null)
                throw new AnalyticsException(string.Format("Unable to find target price factor to evolve corresponding to {0}", GetKey()));

            return (IAssetPrice)result;
        }
    }

    /// <summary>
    /// Model parameters for <see cref="Heston2FactorAssetPriceModel"/>.
    /// </summary>
    [Serializable,
    DisplayName("Heston 2 Factor Asset Price Model Parameters")]
    public class Heston2FactorAssetPriceModelParameters : PriceFactor
    {
        /// <summary>
        /// Mean reversion speed for first factor instantaneous variance.
        /// </summary>
        public double Variance1_Reversion_Speed { get; set; }

        /// <summary>
        /// Mean reversion speed for second factor instantaneous variance.
        /// </summary>
        public double Variance2_Reversion_Speed { get; set; }

        /// <summary>
        /// Mean reversion level for first factor instantaneous variance.
        /// </summary>
        public double Variance1_Reversion_Level { get; set; }

        /// <summary>
        /// Mean reversion level for second factor instantaneous variance.
        /// </summary>
        public double Variance2_Reversion_Level { get; set; }

        /// <summary>
        /// Volatility for first factor instantaneous variance.
        /// </summary>
        public double Variance1_Vol { get; set; }

        /// <summary>
        /// Volatility for second factor instantaneous variance.
        /// </summary>
        public double Variance2_Vol { get; set; }

        /// <summary>
        /// Risk premium for first factor instantaneous variance.
        /// </summary>
        public double Variance1_Risk_Premium { get; set; }

        /// <summary>
        /// Risk premium for second factor instantaneous variance.
        /// </summary>
        public double Variance2_Risk_Premium { get; set; }

        /// <summary>
        /// Correlation between asset price and first factor variance processes.
        /// </summary>
        public double Variance1_Spot_Correlation { get; set; }

        /// <summary>
        /// Correlation between asset price and second factor variance processes.
        /// </summary>
        public double Variance2_Spot_Correlation { get; set; }

        /// <summary>
        /// Initial first factor variance.
        /// </summary>
        public double Initial_Variance1 { get; set; }

        /// <summary>
        /// Initial second factor variance.
        /// </summary>
        public double Initial_Variance2 { get; set; }

        /// <summary>
        /// Mean of the normal variable associated with the jump.
        /// </summary>
        public double Normal_Jump_Mean { get; set; }

        /// <summary>
        /// Volatility of the normal variable associated with the jump.
        /// </summary>
        public double Normal_Jump_Vol { get; set; }

        /// <summary>
        /// Intensity of the jump.
        /// </summary>
        public double Jump_Intensity { get; set; }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor target)
        {
            base.CopyTo(target);
            var obj = (Heston2FactorAssetPriceModelParameters)target;

            obj.Variance1_Reversion_Speed  = this.Variance1_Reversion_Speed;
            obj.Variance2_Reversion_Speed  = this.Variance2_Reversion_Speed;
            obj.Variance1_Reversion_Level  = this.Variance1_Reversion_Level;
            obj.Variance2_Reversion_Level  = this.Variance2_Reversion_Level;
            obj.Variance1_Vol              = this.Variance1_Vol;
            obj.Variance2_Vol              = this.Variance2_Vol;
            obj.Variance1_Risk_Premium     = this.Variance1_Risk_Premium;
            obj.Variance2_Risk_Premium     = this.Variance2_Risk_Premium;
            obj.Variance1_Spot_Correlation = this.Variance1_Spot_Correlation;
            obj.Variance2_Spot_Correlation = this.Variance2_Spot_Correlation;
            obj.Initial_Variance1          = this.Initial_Variance1;
            obj.Initial_Variance2          = this.Initial_Variance2;
            obj.Normal_Jump_Mean           = this.Normal_Jump_Mean;
            obj.Normal_Jump_Vol            = this.Normal_Jump_Vol;
            obj.Jump_Intensity             = this.Jump_Intensity;
        }

        /// <summary>
        /// Populate the model with default parameters.
        /// </summary>
        public override bool PopulateWithDefaults(MarketDataContainer marketData, ErrorList errors)
        {
            Variance1_Reversion_Speed  = 0.1;
            Variance2_Reversion_Speed  = 0.1;
            Variance1_Reversion_Level  = 0.01;
            Variance2_Reversion_Level  = 0.01;
            Variance1_Vol              = 0.1;
            Variance2_Vol              = 0.1;
            Variance1_Risk_Premium     = 0.0;
            Variance2_Risk_Premium     = 0.0;
            Variance1_Spot_Correlation = 0.0;
            Variance2_Spot_Correlation = 0.0;
            Initial_Variance1          = 0.01;
            Initial_Variance2          = 0.01;
            Normal_Jump_Mean           = 0.0;
            Normal_Jump_Vol            = 0.1;
            Jump_Intensity             = 1.0;

            return base.PopulateWithDefaults(marketData, errors);
        }

        /// <inheritdoc />
        public override string[] GetPointIDs()
        {
            var labels = new GenericArray<string>();
            labels.AddRange(new string[]
                            {
                            "Initial_Variance1", "Initial_Variance2", "Jump_Intensity", "Normal_Jump_Mean", "Normal_Jump_Vol",
                            "Variance1_Reversion_Level", "Variance1_Reversion_Speed", "Variance1_Risk_Premium", "Variance1_Spot_Correlation", "Variance1_Vol",
                            "Variance2_Reversion_Level", "Variance2_Reversion_Speed", "Variance2_Risk_Premium", "Variance2_Spot_Correlation", "Variance2_Vol"
                            });

            return labels.ToArray();
        }

        /// <inheritdoc />
        public override Vector[] PointValues(Func<Vector> alloc, double t)
        {
            var values = new GenericArray<Vector>();
            values.AddRange(DeterministicModelUtils.ConvertScalarCollectionToVectorArray(alloc, Initial_Variance1, Initial_Variance2, Jump_Intensity, Normal_Jump_Mean, Normal_Jump_Vol,
                                                                                Variance1_Reversion_Level, Variance1_Reversion_Speed, Variance1_Risk_Premium, Variance1_Spot_Correlation, Variance1_Vol,
                                                                                Variance2_Reversion_Level, Variance2_Reversion_Speed, Variance2_Risk_Premium, Variance2_Spot_Correlation, Variance2_Vol));

            return values.ToArray();
        }

        /// <summary>
        /// Validate model parameters.
        /// </summary>
        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);

            if (Jump_Intensity < 0.0)
                errors.Add(ErrorLevel.Error, string.Format("Jump_Intensity (arrival intensity of the jump) must be positive for {0}.", GetKey()));

            if (Normal_Jump_Vol < 0.0)
                errors.Add(ErrorLevel.Error, string.Format("Normal_Jump_Vol (volatility of the normal process for the jump) must be positive for {0}.", GetKey()));

            if (Variance1_Reversion_Speed <= 0.0)
                errors.Add(ErrorLevel.Error, string.Format("Variance1_Reversion_Speed must be strictly positive for {0}.", GetKey()));

            if (Variance2_Reversion_Speed <= 0.0)
                errors.Add(ErrorLevel.Error, string.Format("Variance2_Reversion_Speed must be strictly positive for {0}.", GetKey()));

            if (Variance1_Reversion_Level <= 0.0)
                errors.Add(ErrorLevel.Error, string.Format("Variance1_Reversion_Level must be strictly positive for {0}.", GetKey()));

            if (Variance2_Reversion_Level < 0.0)
                errors.Add(ErrorLevel.Error, string.Format("Variance2_Reversion_Level must be positive for {0}.", GetKey()));

            if (Variance1_Vol <= 0.0)
                errors.Add(ErrorLevel.Error, string.Format("Variance1_Vol must be strictly positive for {0}.", GetKey()));

            if (Variance2_Vol < 0.0)
                errors.Add(ErrorLevel.Error, string.Format("Variance2_Vol must be positive for {0}.", GetKey()));

            if (Variance1_Risk_Premium < 0.0)
                errors.Add(ErrorLevel.Error, string.Format("Variance1_Risk_Premium must be positive for {0}.", GetKey()));

            if (Variance2_Risk_Premium < 0.0)
                errors.Add(ErrorLevel.Error, string.Format("Variance2_Risk_Premium must be positive for {0}.", GetKey()));

            if (Initial_Variance1 <= 0.0)
                errors.Add(ErrorLevel.Error, string.Format("Initial_Variance1 must be strictly positive for {0}.", GetKey()));

            if (Initial_Variance2 < 0.0)
                errors.Add(ErrorLevel.Error, string.Format("Initial_Variance2 must be positive for {0}.", GetKey()));

            if (Variance1_Spot_Correlation < -1.0 || Variance1_Spot_Correlation > 1.0)
                errors.Add(ErrorLevel.Error, string.Format("Variance1_Spot_Correlation must be between -1.0 and 1.0 for {0}.", GetKey()));

            if (Variance2_Spot_Correlation < -1.0 || Variance2_Spot_Correlation > 1.0)
                errors.Add(ErrorLevel.Error, string.Format("Variance2_Spot_Correlation must be between -1.0 and 1.0 for {0}.", GetKey()));
        }
    }
}
