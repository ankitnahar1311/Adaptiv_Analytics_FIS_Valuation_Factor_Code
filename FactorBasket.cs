/// <owner>
/// Alastair Wilkins
/// </owner>
/// <summary>
/// Equity/Commodity/Fx/Energy basket for use with any equity/commodity/fx/energy deals.
/// </summary>
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Implied Volatility Method Strike Enum: Conditional_Strike or Weighted_Strike.
    /// </summary>
    public enum ImpliedVolatilityMethodStrike
    {
        Conditional_Strike, Weighted_Strike
    }

    /// <summary>
    /// Basket Return Type Enum: Proportional_Factor (S(t) / S(t0)) or Proportional_Change (S(T) / S(t0) - 1).
    /// </summary>
    public enum BasketReturnType
    {
        Proportional_Factor, Proportional_Change
    }

    /// <summary>
    /// Basket components that can have quanto or compo payoff.
    /// </summary>
    public interface IQuantoCompoBasketComponent
    {
        /// <summary>
        /// Returns the payoff type of the basket component.
        /// </summary>
        PayoffType PayoffType();
    }

    /// <summary>
    /// Basket of Prices and Returns components that can have quanto or compo payoff, a reset price and a reset fx rate.
    /// </summary>
    public interface IBasketPricesAndReturnsComponent : IQuantoCompoBasketComponent
    {
        /// <summary>
        /// Gets the known asset / energy price at the basket of returns reset date.
        /// </summary>
        double GetResetPrice();

        /// <summary>
        /// Gets the known FX rate at the basket of returns reset date for compo asset / energy basket components.
        /// </summary>
        double GetResetFxRate();

        /// <summary>
        /// Basket component name.
        /// </summary>
        string GetAssetID();
    }

    /// <summary>
    /// Common Interface for supporting both energy and non energy basket deals.
    /// </summary>
    public interface IBasketPricer
    {
        /// <summary>
        /// Gets the number of scenarios in the simulation.
        /// </summary>
        int NumScenarios
        {
            get;
        }

        /// <summary>
        /// Cache all the factors associated with the basket. This should be called in PreValue().
        /// </summary>
        void GetFactors(PriceFactorList factors, string currency, bool needCompoFxVol, bool needQuantoFxVol);
    }

    /// <summary>
    /// Common Interface for supporting non energy (assets) basket deals.
    /// </summary>
    public interface IAssetFXBasketPricer : IBasketPricer
    {
        /// <summary>
        /// Gets or sets the moment matching approximation method.
        /// </summary>
        MomentMatchingMethod ApproximationMethod
        {
            get; set;
        }

        /// <summary>
        /// Gets or sets the implied volatility method.
        /// </summary>
        ImpliedVolatilityMethodStrike ImpliedVolatilityMethod
        {
            get; set;
        }

        /// <summary>
        /// Gets the spot price.
        /// </summary>
        void SpotPrice(Vector vout, double t);

        /// <summary>
        /// Gets the forward factor.
        /// </summary>
        void ForwardFactor(Vector forwardFactor, double t, double tExpiry);

        /// <summary>
        /// Gets the forward factor for deals that support 3 moment matching.
        /// </summary>
        void ForwardFactor(Vector forwardFactor, double t, Vector strike, double tExpiry);

        /// <summary>
        /// Gets the shift for deals that support 3 moment matching.
        /// </summary>
        void Shift(Vector shift, double t, Vector strike, double tExpiry);

        /// <summary>
        /// Gets the basket volatility.
        /// </summary>
        VectorInter GetBasketVolatility(double t, Vector spot, Vector strike, double tExpiry);

        /// <summary>
        /// Gets the asian basket forward price, vol and shift.
        /// </summary>
        void GetAsianBasketForwardPriceVolShift(Vector forwardPrice, Vector vol, Vector shift, double t, Vector strike, double sumAllSampleWeights, double[] unrealisedSampleTimes, double[] unrealisedSampleWeights);

        /// <summary>
        /// Adds Component information to Intra-valuation diagnostics
        /// </summary>
        void AddIntraValuationDiagnostics(IIntraValuationDiagnosticsWriter writer, double valueTime, double timeToForward, VectorScopedCache.Scope cache);
    }

    /// <summary>
    /// Interface for supporting energy basket deals.
    /// </summary>
    public interface IEnergyBasketPricer : IBasketPricer
    {
        /// <summary>
        /// Gets the basket price.
        /// </summary>
        VectorInter GetBasketPrice(double now, TDate sampleDate);

        /// <summary>
        /// Gets the basket price.
        /// </summary>
        void GetBasketPrice(Vector vout, double now, TDate sampleDate);

        /// <summary>
        /// Gets the basket price.
        /// </summary>
        void GetBasketPrice(Vector vout, double now, TDate sampleDate, Vector[] priceBreakdown);

        /// <summary>
        /// Gets the basket volatility.
        /// </summary>
        void GetBasketVolatility(Vector vout, double t, TDate sampleDate, double tSample, Vector[] priceBreakdown, double strike);

        /// <summary>
        /// Gets the basket volatility.
        /// </summary>
        void GetBasketVolatility(Vector vout, double t, TDate sampleDate, double tSample, Vector[] priceBreakdown, Vector strike);
    }

    /// <summary>
    /// Interface for all basket of prices and returns components.
    /// </summary>
    /// <remarks>This permits equity / commodity baskets to share functionality with FX baskets.
    /// This cannot be done via a change in the hierarchy because the hierarchy permits equity / commodity 
    /// baskets to share quanto / compo functionality with energy baskets and FX baskets do not have quanto / compo 
    /// functionality.</remarks>
    public interface IAssetFxBasketPricesAndReturns
    {
        /// <summary>
        /// Gets or sets the type of the basket.
        /// </summary>
        BasketType  Basket_Type         { get; set; }

        /// <summary>
        /// Gets or sets the reset date.
        /// </summary>
        TDate       Reset_Date          { get; set; }

        /// <summary>
        /// Gets or sets the basket multiplier.
        /// </summary>
        double      Basket_Multiplier   { get; set; }

        /// <summary>
        /// Gets or sets the basket return type.
        /// </summary>
        BasketReturnType Basket_Return_Type { get; set; }

        /// <summary>
        /// Specify a group of correlations to use for this basket.
        /// </summary>
        string Correlation_Set { get; set; }
    }

    /// <summary>
    /// Base class for basket components.
    /// </summary>
    [Serializable]
    public abstract class BasketComponent : IStringConverter
    {
        /// <summary>
        /// Initializes a new instance of the BasketComponent class.
        /// </summary>
        protected BasketComponent()
        {
            Currency = string.Empty;
        }

        /// <summary>
        /// Initializes a new instance and copies the properties from the supplied instance.
        /// </summary>
        protected BasketComponent(BasketComponent original)
        {
            Currency = original.Currency;
        }

        /// <summary>
        /// Gets or sets the currency.
        /// </summary>
        public string Currency
        {
            get; set;
        }

        /// <summary>
        /// Construct from string representation.
        /// </summary>
        public virtual void FromString(string value)
        {
            Property.SetPropPacked(this, value);
        }

        /// <summary>
        /// Return string representation.
        /// </summary>
        public override string ToString()
        {
            return Property.GetPropPacked(this);
        }

        /// <summary>
        /// Basket component name.
        /// </summary>
        public abstract string GetAssetID();

        /// <summary>
        /// Basket component weight.
        /// </summary>
        public abstract double GetWeight();

        /// <summary>
        /// Return true if the basket component payoff type is Compo.
        /// </summary>
        public virtual bool IsCompo()
        {
            var quantoCompoBasketComponent = this as IQuantoCompoBasketComponent;
            return quantoCompoBasketComponent != null && quantoCompoBasketComponent.PayoffType() == PayoffType.Compo;
        }

        /// <summary>
        /// Validate the component properties.
        /// </summary>
        public abstract void Validate(ErrorList errors);
    }

    /// <summary>
    /// Basket component to represent spot market deals executed in unit terms.
    /// </summary>
    [Serializable]
    public abstract class UnitTradedBasketComponent : BasketComponent
    {
        /// <summary>
        /// Initializes a new instance of the UnitTradedBasketComponent class.
        /// </summary>
        protected UnitTradedBasketComponent()
        {
            Asset = string.Empty;
            Units = 1.0;
        }

        /// <summary>
        /// Initializes a new instance and copies the properties from the supplied instance.
        /// </summary>
        protected UnitTradedBasketComponent(UnitTradedBasketComponent original)
            : base(original)
        {
            Asset = original.Asset;
            Units = original.Units;
        }

        /// <summary>
        /// Gets or sets the asset.
        /// </summary>
        public string Asset
        {
            get; set;
        }

        /// <summary>
        /// Gets or sets the units.
        /// </summary>
        public double Units
        {
            get; set;
        }

        /// <summary>
        /// Basket component name.
        /// </summary>
        public override string GetAssetID()
        {
            return Asset;
        }

        /// <summary>
        /// Basket component weight.
        /// </summary>
        public override double GetWeight()
        {
            return Units;
        }

        /// <summary>
        /// Validate the component properties.
        /// </summary>
        public override void Validate(ErrorList errors)
        {
            if (string.IsNullOrWhiteSpace(GetAssetID()))
                errors.Add(ErrorLevel.Error, "Asset in basket component must be specified.");
        }
    }

    /// <summary>
    /// Basket component to represent forward market energy deals executed in volume terms.
    /// </summary>
    [Serializable]
    public abstract class VolumeTradedBasketComponent : BasketComponent, IQuantoCompoBasketComponent
    {
        /// <summary>
        /// Initializes a new instance of the VolumeTradedBasketComponent class.
        /// </summary>
        protected VolumeTradedBasketComponent()
        {
            Weight      = 1.0;
        }

        /// <summary>
        /// Gets or sets the weight.
        /// </summary>
        public double Weight
        {
            get; set;
        }

        /// <summary>
        /// Basket component weight.
        /// </summary>
        public override double GetWeight()
        {
            return Weight;
        }

        /// <summary>
        /// Return true if the basket component payoff type is Compo.
        /// </summary>
        public override bool IsCompo()
        {
            // For energy deals, a basket component is of type "compo" if the component currency is different from
            // the currency of the energy itself. Since the basket component itself does not know the 
            // currency of the energy, we don't have enough information to complete this method.
            // Here we return false mainly to disable the compo mechanism that's common to equity/commodity/energy deals.
            return false;
        }

        /// <summary>
        /// Basket components of energy deals do not have payoff type.
        /// </summary>
        public PayoffType PayoffType()
        {
            throw new NotImplementedException("Basket components of energy deals do not have payoff type. VolumeTradedBasketComponent.PayoffType() not implemented.");
        }
    }

    /// <summary>
    /// Basket component for equity basket deals that only support baskets of prices.
    /// </summary>
    [Serializable]
    public class EquityBasketPricesComponent : UnitTradedBasketComponent, IQuantoCompoBasketComponent
    {
        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        public EquityBasketPricesComponent()
        {
        }

        /// <summary>
        /// Initializes a new instance and copies the properties from the supplied instance.
        /// </summary>
        protected EquityBasketPricesComponent(EquityBasketPricesComponent original)
            : base(original)
        {
            Payoff_Type = original.Payoff_Type;
        }

        /// <summary>
        /// Gets or sets the type of the payoff.
        /// </summary>
        public PayoffType Payoff_Type
        {
            get; set;
        }

        /// <summary>
        /// Returns the payoff type of the basket component.
        /// </summary>
        public PayoffType PayoffType()
        {
            return Payoff_Type;
        }
    }

    /// <summary>
    /// Basket component for equity basket deals that support both basket of prices and returns.
    /// </summary>
    [Serializable]
    public class EquityBasketPricesAndReturnsComponent : EquityBasketPricesComponent, IBasketPricesAndReturnsComponent
    {
        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        public EquityBasketPricesAndReturnsComponent()
        {
        }

        /// <summary>
        /// Initializes a new instance and copies the properties from the supplied instance.
        /// </summary>
        public EquityBasketPricesAndReturnsComponent(EquityBasketPricesAndReturnsComponent original)
            : base(original)
        {
            Known_Asset_Price = original.Known_Asset_Price;
            Known_FX_Rate = original.Known_FX_Rate;
        }

        /// <summary>
        /// Gets or sets the known asset price at the basket of returns reset date.
        /// </summary>
        public double Known_Asset_Price
        {
            get; set;
        }

        /// <summary>
        /// Gets or sets the known FX rate at the basket of returns reset date.
        /// </summary>
        public double Known_FX_Rate
        {
            get; set;
        }

        /// <summary>
        /// Gets the known equity price at the basket of returns reset date.
        /// </summary>
        public double GetResetPrice()
        {
            return Known_Asset_Price;
        }

        /// <summary>
        /// Gets the known FX rate at the basket of returns reset date for compo equity basket components.
        /// </summary>
        public double GetResetFxRate()
        {
            return Known_FX_Rate;
        }
    }

    /// <summary>
    /// Basket component for energy basket deals that only support baskets of prices.
    /// </summary>
    [Serializable]
    public class EnergyBasketPricesComponent : VolumeTradedBasketComponent
    {
        /// <summary>
        /// Initializes a new instance of the EnergyBasketPricesComponent class.
        /// </summary>
        public EnergyBasketPricesComponent()
        {
            Reference_Type = string.Empty;
        }

        /// <summary>
        /// Gets or sets the reference type.
        /// </summary>
        public string Reference_Type
        {
            get; set;
        }

        /// <summary>
        /// Gets asset ID in basket component.
        /// </summary>
        public override string GetAssetID()
        {
            return Reference_Type;
        }

        /// <summary>
        /// Validate the component properties.
        /// </summary>
        public override void Validate(ErrorList errors)
        {
            if (string.IsNullOrWhiteSpace(GetAssetID()))
                errors.Add(ErrorLevel.Error, "Reference Type ID in basket component must be specified.");
        }
    }

    /// <summary>
    /// Basket component for energy basket deals that support both basket of prices and returns.
    /// </summary>
    [Serializable]
    public class EnergyBasketPricesAndReturnsComponent : EnergyBasketPricesComponent, IBasketPricesAndReturnsComponent
    {
        /// <summary>
        /// Gets or sets the known reference price at the basket of returns reset date.
        /// </summary>
        public double Known_Reference_Price
        {
            get; set;
        }

        /// <summary>
        /// Gets or sets the known FX rate at the basket of returns reset date.
        /// </summary>
        public double Known_FX_Rate
        {
            get; set;
        }

        /// <summary>
        /// Gets the known energy price at the basket of returns reset date.
        /// </summary>
        public double GetResetPrice()
        {
            return Known_Reference_Price;
        }

        /// <summary>
        /// Gets the known FX rate at the basket of returns reset date for compo energy basket components.
        /// </summary>
        public double GetResetFxRate()
        {
            return Known_FX_Rate;
        }
    }

    /// <summary>
    /// Basket component for commodity basket deals only support baskets of prices.
    /// </summary>
    [Serializable]
    public class CommodityBasketPricesComponent : UnitTradedBasketComponent, IQuantoCompoBasketComponent
    {
        /// <summary>
        /// Gets or sets the type of the payoff.
        /// </summary>
        public PayoffType Payoff_Type
        {
            get; set;
        }

        /// <summary>
        /// Returns the payoff type of the basket component.
        /// </summary>
        public PayoffType PayoffType()
        {
            return Payoff_Type;
        }
    }

    /// <summary>
    /// Basket component for commodity basket deals that support both basket of prices and returns.
    /// </summary>
    [Serializable]
    public class CommodityBasketPricesAndReturnsComponent : CommodityBasketPricesComponent, IBasketPricesAndReturnsComponent
    {
        /// <summary>
        /// Gets or sets the known asset price at the basket of returns reset date.
        /// </summary>
        public double Known_Asset_Price
        {
            get; set;
        }

        /// <summary>
        /// Gets or sets the known FX rate at the basket of returns reset date.
        /// </summary>
        public double Known_FX_Rate
        {
            get; set;
        }

        /// <summary>
        /// Gets the known commodity price at the basket of returns reset date.
        /// </summary>
        public double GetResetPrice()
        {
            return Known_Asset_Price;
        }

        /// <summary>
        /// Gets the known FX rate at the basket of returns reset date for compo commodity basket components.
        /// </summary>
        public double GetResetFxRate()
        {
            return Known_FX_Rate;
        }
    }

    /// <summary>
    /// Generic basket components list class to be exposed as a property on a deal.
    /// </summary>
    /// <typeparam name="TComponent">Type of the basket components.</typeparam>
    [Serializable]
    public abstract class BasketComponentsList<TComponent> : DisplayableList<TComponent>
        where TComponent : BasketComponent, new()
    {
    }

    /// <summary>
    /// Base basket class.
    /// </summary>
    /// <typeparam name="TComponent">The type of the basket component.</typeparam>
    [TypeConverter(typeof(NestedTypeConverter))]
    [Serializable]
    public abstract class Basket<TComponent> : IStringConverter
        where TComponent : BasketComponent, new()
    {
        protected BasketComponentsList<TComponent> fBasketComponents;

        /// <summary>
        /// Default constructor.
        /// </summary>
        protected Basket()
        {
            Correlation_Set = string.Empty;
        }

        /// <inheritdoc />
        [NonMandatory]
        public string Correlation_Set { get; set; }

        /// <summary>
        /// Construct cashflow from string representation.
        /// </summary>
        public virtual void FromString(string value)
        {
            fBasketComponents.Clear();

            if (string.IsNullOrEmpty(value))
                return;

            string[] propName = value.Split(new char[] { '=' });

            if (propName.Length > 0 && propName[0] != "Basket_Components") // possible if basket is in old format.
                fBasketComponents.FromString(value);
            else
                Property.SetPropPacked(this, value);
        }

        /// <summary>
        /// Return string representation.
        /// </summary>
        public override string ToString()
        {
            return Property.GetPropPacked(this);
        }

        /// <summary>
        /// Returns the basket components list of the basket.
        /// </summary>
        public abstract BasketComponentsList<TComponent> GetBasketComponentsList();

        /// <summary>
        /// Validate the Basket components.
        /// </summary>
        public void Validate(ErrorList errors)
        {
            foreach (var component in GetBasketComponentsList())
                component.Validate(errors);
        }
    }

    /// <summary>
    /// Specialisation of Basket for baskets of prices with Quanto or Compo Basket Components.
    /// </summary>
    /// <typeparam name="TComponent">The type of the basket component.</typeparam>
    [TypeConverter(typeof(NestedTypeConverter))]
    [Serializable]
    public abstract class BasketQuantoCompoComponents<TComponent> : Basket<TComponent>
        where TComponent : BasketComponent, IQuantoCompoBasketComponent, new()
    {
    }

    /// <summary>
    /// Specialization of Basket for baskets of prices and returns.
    /// </summary>
    /// <typeparam name="TComponent">The type of the basket component.</typeparam>
    [TypeConverter(typeof(NestedTypeConverter))]
    [Serializable]
    public abstract class BasketPricesAndReturns<TComponent> : BasketQuantoCompoComponents<TComponent>, IAssetFxBasketPricesAndReturns
        where TComponent : BasketComponent, IBasketPricesAndReturnsComponent, new()
    {
        /// <summary>
        /// Initializes a new instance of the BasketPricesAndReturns class.
        /// </summary>
        protected BasketPricesAndReturns()
        {
            Basket_Type         = BasketType.Prices;
            Reset_Date          = new TDate();
            Basket_Multiplier   = 1.0;
            Basket_Return_Type  = BasketReturnType.Proportional_Factor;
        }

        /// <summary>
        /// Initializes a new instance and copies the properties of the original instance.
        /// </summary>
        protected BasketPricesAndReturns(BasketPricesAndReturns<TComponent> original)
        {
            Basket_Type        = original.Basket_Type;
            Reset_Date         = original.Reset_Date;
            Basket_Multiplier  = original.Basket_Multiplier;
            Basket_Return_Type = original.Basket_Return_Type;
            Correlation_Set    = original.Correlation_Set;
        }

        /// <summary>
        /// Gets or sets the type of the basket.
        /// </summary>
        public BasketType Basket_Type
        {
            get; set;
        }

        /// <summary>
        /// Gets or sets the reset date of the basket for generalised basket of returns deals.
        /// </summary>
        public TDate Reset_Date
        {
            get; set;
        }

        /// <summary>
        /// Gets or sets the basket multiplier for generalised basket of returns deals.
        /// </summary>
        public double Basket_Multiplier
        {
            get; set;
        }

        /// <summary>
        /// Gets or sets the basket return type.
        /// </summary>
        public BasketReturnType Basket_Return_Type
        {
            get; set;
        }
    }

    /// <summary>
    /// Specialization of Basket for deals that only support baskets of prices.
    /// </summary>
    /// <typeparam name="TComponent">The type of the basket component.</typeparam>
    /// <remarks>
    /// Baskets of prices and returns will inherit this.
    /// </remarks>
    [TypeConverter(typeof(NestedTypeConverter))]
    [Serializable]
    public abstract class AssetBasketPrices<TComponent> : BasketQuantoCompoComponents<TComponent>
        where TComponent : UnitTradedBasketComponent, IQuantoCompoBasketComponent, new()
    {
    }

    /// <summary>
    /// Specialization of BasketComponentsList.
    /// </summary>
    [Serializable]
    public class EquityBasketPricesAndReturnsComponentsList : BasketComponentsList<EquityBasketPricesAndReturnsComponent>
    {
    }

    /// <summary>
    /// Specialization of BasketComponentsList.
    /// </summary>
    [Serializable]
    public class EquityBasketPricesComponentsList : BasketComponentsList<EquityBasketPricesComponent>
    {
    }

    /// <summary>
    /// Basket component for FX basket deals that only support baskets of prices.
    /// </summary>
    /// <remarks>FX basket deals have no quanto / compo property. If payoff 
    /// currency != currency, component is treated as quanto.</remarks>
    [Serializable]
    public class FXBasketPricesComponent : UnitTradedBasketComponent
    {
    }

    /// <summary>
    /// Basket component for FX basket deals that support both basket of prices and returns.
    /// </summary>
    /// <remarks>FX basket deals have no quanto / compo property. If payoff 
    /// currency != currency, component is treated as quanto.</remarks>
    [Serializable]
    public class FXBasketPricesAndReturnsComponent : FXBasketPricesComponent
    {
        /// <summary>
        /// Gets or sets the known asset price for generalised basket of returns deals.
        /// </summary>
        public double Known_Asset_Price
        {
            get; set;
        }

        /// <summary>
        /// Gets the known FX price at the basket of returns reset date.
        /// </summary>
        public double GetResetPrice()
        {
            return Known_Asset_Price;
        }
    }

    /// <summary>
    /// Specialization of AssetBasketPrices for equity deals.
    /// </summary>
    [TypeConverter(typeof(NestedTypeConverter))]
    [Serializable]
    public class EquityBasketPrices : AssetBasketPrices<EquityBasketPricesComponent>
    {
        /// <summary>
        /// Initializes a new instance of the EquityBasketPrices class.
        /// </summary>
        public EquityBasketPrices()
        {
            fBasketComponents = new EquityBasketPricesComponentsList();
        }

        /// <summary>
        /// Gets or sets the basket components.
        /// </summary>
        public BasketComponentsList<EquityBasketPricesComponent> Basket_Components
        {
            get { return fBasketComponents; } set { fBasketComponents = value; }
        }

        /// <summary>
        /// Returns the basket components list of the basket.
        /// </summary>
        public override BasketComponentsList<EquityBasketPricesComponent> GetBasketComponentsList()
        {
            return Basket_Components;
        }
    }

    /// <summary>
    /// Specialization of BasketPricesAndReturns for equity deals.
    /// </summary>
    [TypeConverter(typeof(NestedTypeConverter))]
    [Serializable]
    public class EquityBasketPricesAndReturns : BasketPricesAndReturns<EquityBasketPricesAndReturnsComponent>
    {
        private const string FixingsMessage = "calculation of return";

        /// <summary>
        /// Initializes a new instance of the EquityBasketPricesAndReturns class.
        /// </summary>
        public EquityBasketPricesAndReturns()
        {
            fBasketComponents = new EquityBasketPricesAndReturnsComponentsList();
        }

        /// <summary>
        /// Initializes a new instance of the EquityBasketPricesAndReturns class.
        /// </summary>
        /// <remarks>
        /// Attempts to fill in missing values using the <see cref="RateFixingsProvider"/> on the <see cref="PriceFactorList"/>.
        /// </remarks>
        public EquityBasketPricesAndReturns(EquityBasketPricesAndReturns originalBasket, PriceFactorList priceFactors, EquityBasketOptionDeal deal)
            : base(originalBasket)
        {
            fBasketComponents = new EquityBasketPricesAndReturnsComponentsList();

            // For each component we want to try and fill in missing Known_Asset_Price's and missing Known_FX_Rate's with values from the rate fixings file.
            foreach (var basketComponent in originalBasket.Basket_Components)
            {
                fBasketComponents.Add(GetComponentWithFixings(basketComponent, priceFactors, deal));
            }
        }

        /// <summary>
        /// Gets or sets the basket components.
        /// </summary>
        public EquityBasketPricesAndReturnsComponentsList Basket_Components
        {
            get { return (EquityBasketPricesAndReturnsComponentsList)fBasketComponents; } set { fBasketComponents = value; }
        }

        /// <summary>
        /// Returns the basket components list of the basket.
        /// </summary>
        public override BasketComponentsList<EquityBasketPricesAndReturnsComponent> GetBasketComponentsList()
        {
            return Basket_Components;
        }

        /// <summary>
        /// Create a new component from the original component, applying rate-fixings if they are necessary and available.
        /// </summary>
        private EquityBasketPricesAndReturnsComponent GetComponentWithFixings(EquityBasketPricesAndReturnsComponent original, PriceFactorList priceFactors, EquityBasketOptionDeal deal)
        {
            var result = new EquityBasketPricesAndReturnsComponent(original);
            
            if (deal.Basket.Basket_Type == BasketType.Returns && result.Known_Asset_Price == 0.0)
            {
                double equityFixing = priceFactors.RateFixings.GetAssetPriceFixings(priceFactors, typeof(IEquityPrice), new FactorID(original.Asset), original.Currency, Reset_Date, priceFactors.BaseDate, deal, FixingsMessage);
                result.Known_Asset_Price = double.IsNaN(equityFixing) ? 0.0 : equityFixing;
            }

            if (result.Payoff_Type == PayoffType.Compo && result.Known_FX_Rate == 0.0)
            {
                // Fixing for FX rate from asset currency to payoff currency (units of payoff currency per 1 unit of asset currency)
                double fxFixing = priceFactors.RateFixings.GetFxRateFixings(priceFactors, original.Currency, deal.DealCurrency(), Reset_Date, priceFactors.BaseDate, deal, FixingsMessage);
                result.Known_FX_Rate = double.IsNaN(fxFixing) ? 0.0 : fxFixing;
            }

            return result;
        }
    }

    /// <summary>
    /// Specialization of BasketComponentsList for FX basket of prices deals.
    /// </summary>
    [Serializable]
    public class FXBasketPricesComponentsList : BasketComponentsList<FXBasketPricesComponent>
    {
    }

    /// <summary>
    /// Specialization of BasketComponentsList for FX basket of prices and returns deals.
    /// </summary>
    [Serializable]
    public class FXBasketPricesAndReturnsComponentsList : BasketComponentsList<FXBasketPricesAndReturnsComponent>
    {
    }

    /// <summary>
    /// Specialization of Basket for baskets of prices in the FX case.
    /// </summary>
    [TypeConverter(typeof(NestedTypeConverter))]
    [Serializable]
    public class FXBasketPrices : Basket<FXBasketPricesComponent>
    {
        /// <summary>
        /// Initializes a new instance of the FXBasketPrices class.
        /// </summary>
        public FXBasketPrices()
        {
            fBasketComponents = new FXBasketPricesComponentsList();
        }

        /// <summary>
        /// Gets or sets the basket components.
        /// </summary>
        public FXBasketPricesComponentsList Basket_Components
        {
            get { return (FXBasketPricesComponentsList)fBasketComponents; } set { fBasketComponents = value; }
        }

        /// <summary>
        /// Returns the basket components list of the basket.
        /// </summary>
        public override BasketComponentsList<FXBasketPricesComponent> GetBasketComponentsList()
        {
            return Basket_Components;
        }
    }

    /// <summary>
    /// Specialization of Basket for baskets of prices and returns in the FX case.
    /// </summary>
    [TypeConverter(typeof(NestedTypeConverter))]
    [Serializable]
    public class FXBasketPricesAndReturns : Basket<FXBasketPricesAndReturnsComponent>, IAssetFxBasketPricesAndReturns
    {
        /// <summary>
        /// Initializes a new instance of the FXBasketPricesAndReturns class.
        /// </summary>
        public FXBasketPricesAndReturns()
        {
            fBasketComponents   = new FXBasketPricesAndReturnsComponentsList();
            Basket_Type         = BasketType.Prices;
            Reset_Date          = new TDate();
            Basket_Multiplier   = 1.0;
            Basket_Return_Type  = BasketReturnType.Proportional_Factor;
        }

        /// <summary>
        /// Gets or sets the basket components.
        /// </summary>
        public FXBasketPricesAndReturnsComponentsList Basket_Components
        {
            get { return (FXBasketPricesAndReturnsComponentsList)fBasketComponents; } set { fBasketComponents = value; }
        }

        /// <summary>
        /// Gets or sets the type of the basket.
        /// </summary>
        public BasketType Basket_Type
        {
            get; set;
        }

        /// <summary>
        /// Gets or sets the reset date for generalised basket of returns deals.
        /// </summary>
        public TDate Reset_Date
        {
            get; set;
        }

        /// <summary>
        /// Gets or sets the basket multiplier for generalised basket of returns deals.
        /// </summary>
        public double Basket_Multiplier
        {
            get; set;
        }

        /// <summary>
        /// Gets or sets the basket return type.
        /// </summary>
        public BasketReturnType Basket_Return_Type
        {
            get; set;
        }

        /// <summary>
        /// Returns the basket components list of the basket.
        /// </summary>
        public override BasketComponentsList<FXBasketPricesAndReturnsComponent> GetBasketComponentsList()
        {
            return Basket_Components;
        }
    }

    /// <summary>
    /// Specialization of BasketComponentsList for energy basket of prices deals.
    /// </summary>
    [Serializable]
    public class EnergyBasketPricesComponentsList : BasketComponentsList<EnergyBasketPricesComponent>
    {
    }

    /// <summary>
    /// Specialization of BasketComponentsList for energy basket of prices and returns deals.
    /// </summary>
    [Serializable]
    public class EnergyBasketPricesAndReturnsComponentsList : BasketComponentsList<EnergyBasketPricesAndReturnsComponent>
    {
    }

    /// <summary>
    /// Specialization of BasketQuantoCompoComponents for energy basket of prices deals.
    /// </summary>
    [TypeConverter(typeof(NestedTypeConverter))]
    [Serializable]
    public class EnergyBasketPrices : BasketQuantoCompoComponents<EnergyBasketPricesComponent>
    {
        /// <summary>
        /// Initializes a new instance of the EnergyBasketPrices class.
        /// </summary>
        public EnergyBasketPrices()
        {
            fBasketComponents = new EnergyBasketPricesComponentsList();
        }

        /// <summary>
        /// Gets or sets the basket components.
        /// </summary>
        public EnergyBasketPricesComponentsList Basket_Components
        {
            get { return (EnergyBasketPricesComponentsList)fBasketComponents; } set { fBasketComponents = value; }
        }

        /// <summary>
        /// Returns the basket components list of the basket.
        /// </summary>
        public override BasketComponentsList<EnergyBasketPricesComponent> GetBasketComponentsList()
        {
            return Basket_Components;
        }
    }

    /// <summary>
    /// Specialization of BasketPricesAndReturns for energy basket of prices and returns deals.
    /// </summary>
    [TypeConverter(typeof(NestedTypeConverter))]
    [Serializable]
    public class EnergyBasketPricesAndReturns : BasketPricesAndReturns<EnergyBasketPricesAndReturnsComponent>
    {
        /// <summary>
        /// Initializes a new instance of the EnergyBasketPricesAndReturns class.
        /// </summary>
        public EnergyBasketPricesAndReturns()
        {
            fBasketComponents = new EnergyBasketPricesAndReturnsComponentsList();
        }

        /// <summary>
        /// Gets or sets the basket components.
        /// </summary>
        public EnergyBasketPricesAndReturnsComponentsList Basket_Components
        {
            get { return (EnergyBasketPricesAndReturnsComponentsList)fBasketComponents; } set { fBasketComponents = value; }
        }

        /// <summary>
        /// Returns the basket components list of the basket.
        /// </summary>
        public override BasketComponentsList<EnergyBasketPricesAndReturnsComponent> GetBasketComponentsList()
        {
            return Basket_Components;
        }
    }

    /// <summary>
    /// Specialization of BasketComponentsList for commodity basket of prices deals.
    /// </summary>
    [Serializable]
    public class CommodityBasketPricesComponentsList : BasketComponentsList<CommodityBasketPricesComponent>
    {
    }

    /// <summary>
    /// Specialization of BasketComponentsList for commodity basket of prices and returns deals.
    /// </summary>
    [Serializable]
    public class CommodityBasketPricesAndReturnsComponentsList : BasketComponentsList<CommodityBasketPricesAndReturnsComponent>
    {
    }

    /// <summary>
    /// Specialization of AssetBasketPrices for commodity basket of prices deals.
    /// </summary>
    [Serializable]
    public class CommodityBasketPrices : AssetBasketPrices<CommodityBasketPricesComponent>
    {
        /// <summary>
        /// Initializes a new instance of the CommodityBasketPrices class.
        /// </summary>
        public CommodityBasketPrices()
        {
            fBasketComponents = new CommodityBasketPricesComponentsList();
        }

        /// <summary>
        /// Gets or sets the basket components.
        /// </summary>
        public CommodityBasketPricesComponentsList Basket_Components
        {
            get { return (CommodityBasketPricesComponentsList)fBasketComponents; } set { fBasketComponents = value; }
        }

        /// <summary>
        /// Returns the basket components list of the basket.
        /// </summary>
        public override BasketComponentsList<CommodityBasketPricesComponent> GetBasketComponentsList()
        {
            return Basket_Components;
        }
    }

    /// <summary>
    /// Specialization of BasketPricesAndReturns for commodity basket of prices and returns deals.
    /// </summary>
    [Serializable]
    public class CommodityBasketPricesAndReturns : BasketPricesAndReturns<CommodityBasketPricesAndReturnsComponent>
    {
        /// <summary>
        /// Initializes a new instance of the CommodityBasketPricesAndReturns class.
        /// </summary>
        public CommodityBasketPricesAndReturns()
        {
            fBasketComponents = new CommodityBasketPricesAndReturnsComponentsList();
        }

        /// <summary>
        /// Gets or sets the basket components.
        /// </summary>
        public CommodityBasketPricesAndReturnsComponentsList Basket_Components
        {
            get { return (CommodityBasketPricesAndReturnsComponentsList)fBasketComponents; } set { fBasketComponents = value; }
        }

        /// <summary>
        /// Returns the basket components list of the basket.
        /// </summary>
        public override BasketComponentsList<CommodityBasketPricesAndReturnsComponent> GetBasketComponentsList()
        {
            return Basket_Components;
        }
    }

    /// <summary>
    /// Basket pricer composing of lists of price factors associated with the basket components. Contains methods to register and cache
    /// the component equity prices, volatilities and correlations, and methods to return an (approximate)
    /// price, volatility, yield and shift (if any) of the basket as a whole by using a moment-matching technique.
    /// </summary>
    /// <typeparam name="TPrice">The type of the price factor.</typeparam>
    /// <typeparam name="TComponent">The type of the basket component.</typeparam>
    /// <remarks>
    /// After the first (two or three) moment matching calculation on a new valuation date, we store the price, volatility and shift to improve performance.
    /// These fields are not used in the Asian case.
    /// </remarks>
    [Serializable]
    public abstract class BasketPricer<TPrice, TComponent> : List<TComponent>, IBasketPricer
        where TPrice : class, IPriceFactor
        where TComponent : BasketComponent, new()
    {
        [NonSerialized]
        protected TPrice[] fPrices = null;
        [NonSerialized]
        protected CorrelationHelper[][] fCorrelations = null;
        [NonSerialized]
        protected IFxRate[] fFxRates = null;
        [NonSerialized]
        protected IFxRate fPayoffCcy = null;

        // Price factors needed for quanto and compo adjustments
        [NonSerialized]
        protected FXVolHelper[] fFxVolatilities = null;
        [NonSerialized]
        protected CorrelationHelper[][] fAssetFxCorrelations = null;
        [NonSerialized]
        protected CorrelationHelper[][] fFxFxCorrelations = null;
        protected bool fIsTwoMomentEquationsSolved = false;
        protected double fCurrentTime = 0.0;
        protected double fTimeExpiry = 0.0;
        protected Vector fStrike = null;
        protected Vector fStDev = null;
        protected Vector fForwardPrice = null;
        protected string fCorrelationSet = string.Empty;

        /// <summary>
        /// Initializes a new instance of the BasketPricer class.
        /// </summary>
        /// <remarks>This constructor takes a basket as an argument and assembles a pricer with a shallow
        /// copy of the basket components (as they have no state info), which it needs both to 
        /// assemble its pricefactor lists and for some of its calculations.</remarks>
        protected BasketPricer(Basket<TComponent> other)
        {
            foreach (TComponent component in other.GetBasketComponentsList())
            {
                Add(component);
            }

            fCorrelationSet = other.Correlation_Set;
        }

        /// <summary>
        /// Returns the number of scenario paths.
        /// </summary>
        public int NumScenarios
        {
            get
            {
                if (fPrices != null && fPrices.Length > 0)
                    return fPrices[0].GetParent().NumScenarios;

                throw new AnalyticsException("Basket pricer contains no prices.");
            }
        }

        /// <summary>
        /// Cache all the factors associated with the basket. This should be called in PreValue().
        /// </summary>
        public virtual void GetFactors(PriceFactorList factors, string payoffCcy, bool needCompoFxVol, bool needQuantoFxVol)
        {
            // Initialise pricefactor lists
            fPrices       = new TPrice[Count];
            fCorrelations = new CorrelationHelper[Count][];
            fFxRates      = new IFxRate[Count];

            fPayoffCcy           = factors.GetInterface<IFxRate>(payoffCcy);
            fFxVolatilities      = new FXVolHelper[Count];
            fAssetFxCorrelations = new CorrelationHelper[Count][];
            fFxFxCorrelations    = new CorrelationHelper[Count][];

            for (int i = 0; i < Count; i++)
            {
                // Cache underlying spot/forward price - vol cached in specialization of class as method is different depending on the underlying type
                fPrices[i] = factors.GetInterface<TPrice>(this[i].GetAssetID());

                fCorrelations[i]        = new CorrelationHelper[Count];
                fFxFxCorrelations[i]    = new CorrelationHelper[Count];
                for (int j = 0; j < i; j++)
                {
                    // Correlations between pairs of assets
                    if (this[i].GetAssetID() != this[j].GetAssetID() || this[i].Currency != this[j].Currency)
                        fCorrelations[i][j] = CorrelationHelper.Get(factors, fCorrelationSet, typeof(TPrice), this[i].GetAssetID(), this[i].Currency,
                                                                             typeof(TPrice), this[j].GetAssetID(), this[j].Currency);

                    // Correlations between FX rates for pairs of compo basket components
                    if (this[j].Currency != this[i].Currency && this[i].Currency != payoffCcy && this[i].IsCompo() && this[j].Currency != payoffCcy && this[j].IsCompo())
                        fFxFxCorrelations[i][j] = CorrelationHelper.Get(factors, typeof(IFxRate), this[i].Currency, payoffCcy,
                                                                                 typeof(IFxRate), this[j].Currency, payoffCcy);

                    fCorrelations[j][i]     = fCorrelations[i][j];
                    fFxFxCorrelations[j][i] = fFxFxCorrelations[i][j];
                }

                // Correlations between asset prices and FX rates
                fAssetFxCorrelations[i] = new CorrelationHelper[Count];
                for (int j = 0; j < Count; ++j)
                {
                    if (this[j].Currency != payoffCcy && ((!this[j].IsCompo() && j == i) || (this[j].IsCompo() && needCompoFxVol)))
                    {
                        fAssetFxCorrelations[i][j] = CorrelationHelper.Get(factors, typeof(TPrice), this[i].GetAssetID(), this[i].Currency,
                                                                                    typeof(FxRate), this[j].Currency, payoffCcy);
                    }
                }

                if (this[i].Currency == payoffCcy)
                {
                    fFxRates[i] = fPayoffCcy;
                }
                else
                {
                    fFxRates[i] = factors.GetInterface<IFxRate>(this[i].Currency);
                }
            }
        }

        /// <summary>
        /// Returns the volatility of the basket.
        /// </summary>
        public virtual void Volatility(Vector vout, double t, Vector strike, double tExpiry)
        {
            EnsureTwoMomentEquationsSolved(t, strike, tExpiry);
            vout.Assign(fStDev);
        }

        /// <summary>
        /// Returns the default value for the reset date spot price for basket of returns deals.
        /// </summary>
        public virtual void GetDefaultResetPrice(Vector resetSpotPrice, int componentIndex)
        {
            throw new AnalyticsException("BasketPrice.GetDefaultResetPrice() only used in basket of returns deals.");
        }

        /// <summary>
        /// Gets the reset date spot price for basket of returns deals.
        /// </summary>
        public virtual void GetResetPrice(Vector resetPrice, int index)
        {
            throw new AnalyticsException("BasketPrice.GetResetPrice() only used in basket of returns deals.");
        }

        /// <summary>
        /// Initialise the variables (forward prices and covariances).
        /// </summary>
        /// <remarks> 
        /// Initialises variables required for both two and three moment calculations.
        /// </remarks>
        protected void InitialiseMomentVariables(double t, Vector strike, double tExpiry, List<Vector> weightedForwardPrices, VectorMatrix covariance)
        {
            bool[]   isCompo                        = new bool[Count];
            Vector[] volatilities                   = new Vector[Count];
            Vector[] fxVolatilities                 = new Vector[Count];
            Vector[] componentResetVolatilities     = new Vector[Count];
            Vector[] componentExpiryVolatilities    = new Vector[Count];
            Vector[] fxResetVolatilities            = new Vector[Count];
            Vector[] fxExpiryVolatilities           = new Vector[Count];

            using (var cache = Vector.Cache(NumScenarios))
            {
                for (int assetIndex = 0; assetIndex < Count; ++assetIndex)
                {
                    volatilities[assetIndex]                 = cache.Get();
                    fxVolatilities[assetIndex]               = cache.Get();
                    componentResetVolatilities[assetIndex]   = cache.Get();
                    componentExpiryVolatilities[assetIndex]  = cache.Get();
                    fxResetVolatilities[assetIndex]          = cache.Get();
                    fxExpiryVolatilities[assetIndex]         = cache.Get();

                    InitialiseComponentForwardPricesFXVol(t, tExpiry, assetIndex, weightedForwardPrices[assetIndex], fxVolatilities[assetIndex], fxResetVolatilities[assetIndex], fxExpiryVolatilities[assetIndex], ref isCompo[assetIndex]);
                }

                GetVolatilities(volatilities, t, tExpiry, strike, fxVolatilities, componentExpiryVolatilities, componentResetVolatilities, fxVolatilities, fxResetVolatilities, isCompo);
                GetMatrixOfCovariances(covariance, t, tExpiry, volatilities, fxVolatilities, componentResetVolatilities, componentExpiryVolatilities, fxResetVolatilities, fxExpiryVolatilities, isCompo);
            }
        }

        /// <summary>
        /// Get the volatility of each component of the basket.
        /// </summary>
        protected virtual void GetVolatilities(Vector[] volatilities, double t, double tExpiry, Vector strike, Vector[] fxVolatilities, Vector[] componentExpiryVolatilities, Vector[] componentResetVolatilities, Vector[] fxExpiryVolatilities, Vector[] fxResetVolatilities, bool[] isCompo)
        {
            GetWeightedAverageVolatilities(volatilities, t, tExpiry, componentExpiryVolatilities, componentResetVolatilities, strike);
        }

        /// <summary>
        /// Calculate the covariances between basket components.
        /// </summary>
        protected void GetMatrixOfCovariances(VectorMatrix covariance, double t, double tExpiry, Vector[] volatilities, Vector[] fxVolatilities, Vector[] componentResetVolatilities, Vector[] componentExpiryVolatilities, Vector[] fxResetVolatilities, Vector[] fxExpiryVolatilities, bool[] isCompo)
        {
            for (int assetIndex1 = 0; assetIndex1 < Count; ++assetIndex1)
            {
                for (int assetIndex2 = 0; assetIndex2 <= assetIndex1; assetIndex2++)
                {
                    GetCovariance(covariance[assetIndex1, assetIndex2], volatilities[assetIndex1], volatilities[assetIndex2],
                                  fxVolatilities[assetIndex1], fxVolatilities[assetIndex2],
                                  componentExpiryVolatilities[assetIndex1], componentExpiryVolatilities[assetIndex2],
                                  componentResetVolatilities[assetIndex1], componentResetVolatilities[assetIndex2],
                                  fxExpiryVolatilities[assetIndex1], fxExpiryVolatilities[assetIndex2],
                                  fxResetVolatilities[assetIndex1], fxResetVolatilities[assetIndex2], assetIndex1, assetIndex2,
                                  t, tExpiry, isCompo[assetIndex1], isCompo[assetIndex2]);

                    double tau;
                    GetPeriod(t, tExpiry, out tau);

                    covariance[assetIndex1, assetIndex2].Assign(covariance[assetIndex1, assetIndex2] * tau);

                    covariance[assetIndex2, assetIndex1] = covariance[assetIndex1, assetIndex2];
                }
            }
        }

        /// <summary>
        /// Initialise forward price and fx volatilities of a component.
        /// </summary>
        protected virtual void InitialiseComponentForwardPricesFXVol(double t, double tExpiry, int assetIndex, Vector weightedForwardPrices, Vector fxVolatilities, Vector fxResetVolatilities, Vector fxExpiryVolatilities, ref bool isCompo)
        {
            GetWeightedComponentForwardPrice(weightedForwardPrices, assetIndex, t, tExpiry);

            if (fFxVolatilities != null && this[assetIndex].IsCompo())
            {
                isCompo = true;
                GetComponentFXVolatility(fxVolatilities, fxExpiryVolatilities, fxResetVolatilities, t, tExpiry, assetIndex);
            }
        }

        /// <summary>
        /// First moment of the basket.
        /// </summary>
        protected void FirstMoment(Vector vout, Vector[] weightedForwardPrices)
        {
            vout.Clear();
            for (int assetIndex = 0; assetIndex < Count; ++assetIndex)
            {
                vout.Add(weightedForwardPrices[assetIndex]);
            }
        }

        /// <summary>
        /// Second moment of the basket.
        /// </summary>
        protected void SecondMoment(Vector vout, Vector[] weightedForwardPrices, VectorMatrix expCovariances)
        {
            using (var cache = Vector.Cache(NumScenarios))
            {
                Vector m2         = cache.GetClear();
                Vector m2Cross    = cache.GetClear();

                for (int assetIndex1 = 0; assetIndex1 < Count; ++assetIndex1)
                {
                    m2Cross.Clear();
                    for (int assetIndex2 = 0; assetIndex2 < assetIndex1; assetIndex2++)
                    {
                        m2Cross.Add(expCovariances[assetIndex1, assetIndex2] * weightedForwardPrices[assetIndex2]);
                    }

                    // Compo adjustments (if any) are already included in the covariance terms
                    m2.Add(weightedForwardPrices[assetIndex1] * (expCovariances[assetIndex1, assetIndex1] * weightedForwardPrices[assetIndex1] + 2.0 * m2Cross));
                }

                vout.Assign(m2);
            }
        }

        /// <summary>
        /// Solves the two moment matching system and stores calculation variables.
        /// </summary>
        /// <remarks>
        /// This method is only called once per valuation date.
        /// Contrary to the Asian basket case, fStDev is not time dependent (the volatility of the basket is fStDev * sqrt(T)).
        /// </remarks>
        protected void SolveTwoMomentEquations(double t, Vector strike, double tExpiry)
        {
            if (fStrike == null)
            {
                fStrike         = Vector.Create(NumScenarios);
                fForwardPrice   = Vector.Create(NumScenarios);
                fStDev          = Vector.Create(NumScenarios);
            }

            using (var cache = Vector.Cache(NumScenarios))
            {
                double tau;
                GetPeriod(t, tExpiry, out tau);

                if (Count == 0 || tau <= 0)
                {
                    fForwardPrice.Assign(0);
                    fStDev.Assign(0);
                    return;
                }

                var weightedForwardPrices = new List<Vector>(Count);
                var covariance            = new VectorMatrix(Count, Count, NumScenarios, VectorAllocation.AllocateFromCache(cache));

                for (int assetIndex = 0; assetIndex < Count; ++assetIndex)
                    weightedForwardPrices.Add(cache.Get());

                InitialiseMomentVariables(t, strike, tExpiry, weightedForwardPrices, covariance);

                MomentMatchingAlgorithm.MomentMatching(null, fForwardPrice, fStDev, weightedForwardPrices.ToList(), covariance, MomentMatchingMethod.Two_Moment_Log_Normal);
                fStDev.MultiplyBy(tau >= CalcUtils.MinTime ? 1.0 / Math.Sqrt(tau) : 0.0);

                fCurrentTime    = t;
                fTimeExpiry     = tExpiry;
                fStrike.Assign(strike);
                fIsTwoMomentEquationsSolved = true;
            }
        }

        /// <summary>
        /// Ensures the 2 moment equations are only solved once per valuation date.
        /// </summary>
        /// <remarks>Solves two-moment matching equations if they have not yet been solved for this valuation date.
        /// Otherwise, uses stored variables.</remarks>
        protected void EnsureTwoMomentEquationsSolved(double t, Vector strike, double tExpiry)
        {
            if (!(fIsTwoMomentEquationsSolved && CalcUtils.IsTiny(t - fCurrentTime) && CalcUtils.IsTiny(tExpiry - fTimeExpiry) && fStrike != null))
            {
               SolveTwoMomentEquations(t, strike, tExpiry);
            }
            else
            {
                using (var cache = Vector.Cache(NumScenarios))
                {
                    Vector commpareMoneyness = cache.Get(fStrike - strike);
                    double res;
                    if (!(commpareMoneyness.AllElementsTheSame(out res) && CalcUtils.IsTiny(res)))
                        SolveTwoMomentEquations(t, strike, tExpiry);
                }
            }
        }

        /// <summary>
        /// Get period to calculate volatility.
        /// </summary>
        protected virtual void GetPeriod(double t, double tExpiry, out double tau)
        {
            tau = tExpiry - t;
        }

        /// <summary>
        /// Component forward price multiplied by weight.
        /// </summary>
        protected abstract void GetWeightedComponentForwardPrice(Vector vout, int index, double t, double tExpiry);

        /// <summary>
        /// Volatility of each basket component with moneyness set to ratio of basket strike to basket spot price.
        /// </summary>
        protected abstract void GetWeightedAverageVolatilities(Vector[] volatilities, double t, double tExpiry, Vector[] expiryVolatilities, Vector[] resetVolatilities, Vector strike);

        /// <summary>
        /// Covariance of component I and component J.
        /// </summary>
        /// <remarks>
        /// Handles the compo adjustments.
        /// </remarks>
        protected virtual void GetCovariance(Vector covariance, Vector volatilityI, Vector volatilityJ, Vector fxVolatilityI, Vector fxVolatilityJ, Vector componentExpiryVolatilityI, Vector componentExpiryVolatilityJ, Vector componentResetVolatilityI, Vector componentResetVolatilityJ, Vector fxExpiryVolatilityI, Vector fxExpiryVolatilityJ, Vector fxResetVolatilityI, Vector fxResetVolatilityJ, int firstAssetIndex, int secondAssetIndex, double t, double tExpiry, bool isCompoI, bool isCompoJ)
        {
            covariance.Assign(volatilityI * volatilityJ);

            if (fCorrelations[firstAssetIndex][secondAssetIndex] != null)
                covariance.MultiplyBy(fCorrelations[firstAssetIndex][secondAssetIndex].Get(t));

            if (isCompoJ)
                covariance.Add(fAssetFxCorrelations[firstAssetIndex][secondAssetIndex].Get(t) * volatilityI * fxVolatilityJ);

            if (isCompoI)
                covariance.Add(fAssetFxCorrelations[secondAssetIndex][firstAssetIndex].Get(t) * volatilityJ * fxVolatilityI);

            if (isCompoI && isCompoJ)
            {
                if (this[firstAssetIndex].Currency == this[secondAssetIndex].Currency)
                    covariance.Add(fxVolatilityI * fxVolatilityJ);
                else
                    covariance.Add(fFxFxCorrelations[firstAssetIndex][secondAssetIndex].Get(t) * fxVolatilityI * fxVolatilityJ);
            }
        }

        /// <summary>
        /// Get FX Volatility of component.
        /// </summary>
        protected virtual void GetComponentFXVolatility(Vector fxTotalVol, Vector fxExpiryVol, Vector fxResetVol, double t, double tExpiry, int componentIndex)
        {
            fxTotalVol.Assign(fFxVolatilities[componentIndex].Get(t, null, null, tExpiry));
        }
    }

    /// <summary>
    /// Basket pricer for spot market products: equities, FX and commodities.
    /// </summary>
    /// <typeparam name="TPrice">The type of the price factor.</typeparam>
    /// <typeparam name="TComponent">The type of the basket component.</typeparam>
    [Serializable]
    public abstract class AssetFXBasketPricer<TPrice, TComponent> : BasketPricer<TPrice, TComponent>, IAssetFXBasketPricer
        where TPrice : class, IAssetPrice
        where TComponent : UnitTradedBasketComponent, new()
    {
        [NonSerialized]
        protected List<ISpotProcessVol> fVols = null;

        private bool fIsThreeMomentEquationsSolved = false;
        private Vector fShift = null;

        /// <summary>
        /// Initializes a new instance of the AssetFXBasketPricer class.
        /// </summary>
        protected AssetFXBasketPricer(Basket<TComponent> other)
            : base(other)
        {
        }

        /// <summary>
        /// Specify the moment matching method.
        /// </summary>
        public MomentMatchingMethod ApproximationMethod
        {
            get; set;
        }

        /// <summary>
        /// Specify the method used to compute the strike used to determine the implied volatility.
        /// </summary>
        public ImpliedVolatilityMethodStrike ImpliedVolatilityMethod
        {
            get; set;
        }

        /// <summary>
        /// Cache all the factors associated with the basket and initialise price factor lists. This should be called in PreValue().
        /// </summary>
        public override void GetFactors(PriceFactorList factors, string payoffCcy, bool needCompoFxVol, bool needQuantoFxVol)
        {
            base.GetFactors(factors, payoffCcy, needCompoFxVol, needQuantoFxVol);
            fVols = new List<ISpotProcessVol>();
        }

        /// <summary>
        /// Returns the shift from the shifted log normal approximation of the basket.
        /// </summary>
        /// <remarks> The shift is of course equal to 0 when the basket is approximated by a log normal random variable (two-moment matching approach).</remarks>
        public void Shift(Vector vout, double t, Vector strike, double tExpiry)
        {
            if (ApproximationMethod == MomentMatchingMethod.Three_Moment_Shifted_Log_Normal)
            {
                EnsureThreeMomentEquationsSolved(t, strike, tExpiry);
                vout.Assign(fShift);
            }
            else
                vout.Assign(0.0);
        }

        /// <summary>
        /// Returns the volatility of the basket according to the moment matching approach selected.
        /// </summary>
        /// <remarks>
        /// The fStDev class member is not time dependent in non-Asian case (the volatility of the basket is fStDev * sqrt(T)).
        /// </remarks>
        public override void Volatility(Vector vout, double t, Vector strike, double tExpiry)
        {
            if (ApproximationMethod == MomentMatchingMethod.Three_Moment_Shifted_Log_Normal)
                EnsureThreeMomentEquationsSolved(t, strike, tExpiry);
            else
                EnsureTwoMomentEquationsSolved(t, strike, tExpiry);

            vout.Assign(fStDev);
        }

        /// <summary>
        /// Basket spot price at time t.
        /// </summary>
        public virtual void SpotPrice(Vector spotPrice, double t)
        {
            spotPrice.Clear();
            using (var cache = Vector.Cache(NumScenarios))
            {
                Vector spot = cache.Get();
                for (int i = 0; i < Count; ++i)
                {
                    GetWeightedComponentSpotPrice(spot, i, t);
                    spotPrice.Add(spot);
                }
            }

            spotPrice.MultiplyBy(fPayoffCcy.Get(t));
        }

        /// <inheritdoc />
        public void AddIntraValuationDiagnostics(IIntraValuationDiagnosticsWriter writer, double valueTime, double timeToForward, VectorScopedCache.Scope cache)
        {
            DoAddIntraValuationDiagnostics(writer, valueTime, timeToForward, cache);
        }

        /// <summary>
        /// Basket forward price divided by basket spot price.
        /// </summary>
        /// <remarks> Use by valuation classes that do not need to compute the volatility (e.g. basket swaps).</remarks>
        public virtual void ForwardFactor(Vector forwardFactor, double t, double tExpiry)
        {
            if (tExpiry <= t || Count == 0)
            {
                forwardFactor.Assign(1.0);
                return;
            }

            using (var cache = Vector.Cache(NumScenarios))
            {
                Vector spotPrice        = cache.GetClear();
                Vector forwardPrice     = cache.GetClear();
                Vector spot             = cache.Get();
                Vector forward          = cache.Get();

                for (int i = 0; i < Count; ++i)
                {
                    GetWeightedComponentSpotPrice(spot, i, t);
                    GetComponentForwardFactor(forward, i, t, tExpiry);
                    forward.MultiplyBy(spot);
                    forwardPrice.Add(forward);
                    spotPrice.Add(spot);
                }

                forwardFactor.AssignQuotient(forwardPrice, spotPrice);
            }
        }

        /// <summary>
        /// Returns the forward factor used in Black formula according to the moment matching approach selected.
        /// </summary>
        /// <remarks> Use by valuation classes that need to compute the volatility (e.g. basket options).</remarks>
        public void ForwardFactor(Vector vout, double t, Vector strike, double tExpiry)
        {
            using (var cache = Vector.Cache(NumScenarios))
            {
                Vector forwardPrice = cache.Get();
                Vector spot         = cache.Get();

                SpotPrice(spot, t);
                ForwardPrice(forwardPrice, t, strike, tExpiry);
                vout.Assign(forwardPrice * fPayoffCcy.Get(t) / spot);
            }
        }

        /// <summary>
        /// Get the volatility of the basket.
        /// </summary>
        /// <remarks> The volatility does not include the time (need to be modified when Black Formula is applied). </remarks>
        public virtual VectorInter GetBasketVolatility(double t, Vector spot, Vector strike, double tExpiry)
        {
            VectorInter v = VectorInter.Get(NumScenarios);
            Volatility(v.V, t, strike, tExpiry);
            return v;
        }

        /// <summary>
        /// Get the forward price, the volatility and the shift of an Asian basket using a three-moment matching approach.
        /// </summary>
        /// <remarks> 
        /// The volatility in Asian case includes the time (no need to be modified when Black Forumla is applied).
        /// Should be called inside the valuation object.
        /// </remarks>
        public virtual void GetAsianBasketForwardPriceVolShift(Vector forwardPrice, Vector vol, Vector shift, double t, Vector strike, double sumAllSampleWeights, double[] unrealisedSampleTimes, double[] unrealisedSampleWeights)
        {
            SolveThreeMomentEquationsAsian(forwardPrice, vol, shift, t, strike, sumAllSampleWeights, unrealisedSampleTimes, unrealisedSampleWeights);
        }

        /// <summary>
        /// Basket forward price in base currency.
        /// </summary>
        protected VectorInter ForwardPrice(double t, double tExpiry)
        {
            VectorInter v = VectorInter.Get(NumScenarios);
            ForwardPrice(v.V, t, tExpiry);
            return v;
        }

        /// <summary>
        /// Basket forward price in base currency.
        /// </summary>
        protected void ForwardPrice(Vector forwardPrice, double t, double tExpiry)
        {
            if (tExpiry <= t || Count == 0)
            {
                forwardPrice.Assign(SpotPrice(t));
            }

            using (var cache = Vector.Cache(NumScenarios))
            {
                Vector spot = cache.Get();
                Vector forward = cache.Get();
                forwardPrice.Clear();

                for (int i = 0; i < Count; ++i)
                {
                    GetWeightedComponentSpotPrice(spot, i, t);
                    GetComponentForwardFactor(forward, i, t, tExpiry);
                    forward.MultiplyBy(spot);
                    forwardPrice.Add(forward);
                }

                forwardPrice.AssignProduct(forwardPrice, fPayoffCcy.Get(t));
            }
        }

        /// <summary>
        /// Get the volatility of each component of the basket.
        /// </summary>
        protected override void GetVolatilities(Vector[] volatilities, double t, double tExpiry, Vector strike, Vector[] fxVolatilities, Vector[] componentExpiryVolatilities, Vector[] componentResetVolatilities, Vector[] fxExpiryVolatilities, Vector[] fxResetVolatilities, bool[] isCompo)
        {
            if (ImpliedVolatilityMethod == ImpliedVolatilityMethodStrike.Weighted_Strike)
                GetWeightedAverageVolatilities(volatilities, t, tExpiry, componentExpiryVolatilities, componentResetVolatilities, strike);
            else
                GetConditionalExpectationVolatilities(volatilities, componentExpiryVolatilities, componentResetVolatilities, fxVolatilities, fxExpiryVolatilities, fxResetVolatilities, t, strike, tExpiry, isCompo);
        }

        /// <summary>
        /// Returns the forward price used in Black formula according to the moment matching approach selected.
        /// </summary>
        protected void ForwardPrice(Vector vout, double t, Vector strike, double tExpiry)
        {
            if (ApproximationMethod == MomentMatchingMethod.Three_Moment_Shifted_Log_Normal)
                EnsureThreeMomentEquationsSolved(t, strike, tExpiry);
            else
                EnsureTwoMomentEquationsSolved(t, strike, tExpiry);

            vout.Assign(fForwardPrice);
        }

        /// <summary>
        /// Component forward price divided by component spot price.
        /// </summary>
        protected virtual void GetComponentForwardFactor(Vector forwardFactor, int componentIndex, double t, double tExpiry)
        {
            fPrices[componentIndex].ForwardFactor(forwardFactor, t, tExpiry, fFxRates[componentIndex]);

            if (fFxVolatilities[componentIndex] == null)
                return; // equity currency same as payoff currency

            if (this[componentIndex].IsCompo())
            {
                // Multiply by equity to payoff currency forward factor
                forwardFactor.MultiplyBy(fFxRates[componentIndex].ForwardFactor(t, tExpiry, fPayoffCcy));
            }
            else
            {
                // quanto adjustment: use ATM vols
                forwardFactor.MultiplyBy(VectorMath.Exp((t - tExpiry) * fAssetFxCorrelations[componentIndex][componentIndex].Get(t) * fFxVolatilities[componentIndex].Get(t, null, null, tExpiry) * fVols[componentIndex].Get(t, null, null, tExpiry)));
            }
        }

        /// <summary>
        /// Component forward price multiplied by weight.
        /// </summary>
        protected override void GetWeightedComponentForwardPrice(Vector vout, int index, double t, double tExpiry)
        {
            using (var cache = Vector.CacheLike(vout))
            {
                Vector spot = cache.Get();
                GetWeightedComponentSpotPrice(spot, index, t);
                GetComponentForwardFactor(vout, index, t, tExpiry);
                vout.MultiplyBy(spot);
            }
        }

        /// <summary>
        /// Volatility of each basket component with moneyness set to ratio of basket strike to basket spot price.
        /// </summary>
        protected override void GetWeightedAverageVolatilities(Vector[] volatilities, double t, double tExpiry, Vector[] expiryVolatilities, Vector[] resetVolatilities, Vector strike)
        {
            using (var cache = Vector.Cache(NumScenarios))
            {
                Vector spot = cache.Get();

                SpotPrice(spot, t);
                spot.Assign(spot / fPayoffCcy.Get(t));
                for (int assetIndex = 0; assetIndex < Count; ++assetIndex)
                {
                    // Basket spot price and basket strike are used as basket component spot price and component strike (the volatility depends only on the moneyness)
                    GetComponentVolatility(volatilities[assetIndex], expiryVolatilities[assetIndex], resetVolatilities[assetIndex], assetIndex, t, spot, strike, tExpiry);
                }
            }
        }

        /// <summary>
        /// Volatility of component.
        /// </summary>
        protected virtual void GetComponentVolatility(Vector vout, Vector expiryVolatility, Vector resetVolatility, int index, double t, Vector spot, Vector strike, double tExpiry)
        {
            vout.Assign(fVols[index].Get(t, spot, strike, tExpiry));
        }

        /// <summary>
        /// Weight of component.
        /// </summary>
        protected virtual void GetComponentWeight(Vector componentSingleBasketWeight, int assetIndex)
        {
            componentSingleBasketWeight.Assign(this[assetIndex].Units);
        }

        /// <summary>
        /// Adds Component information to Intra-valuation diagnostics
        /// </summary>
        protected virtual void DoAddIntraValuationDiagnostics(IIntraValuationDiagnosticsWriter writer, double valueTime, double timeToForward, VectorScopedCache.Scope cache)
        {
        }

        /// <summary>
        /// Volatility of each basket component with strike used in the volatility surface based on a conditional expectation.
        /// </summary>
        /// <remarks>
        /// Setting the value of the cost of carry term (b) results in:
        /// omega[i]        := adjusted weight of component i
        /// sigmaY[i]       := ATM volatility of component i
        /// muY[i]          := mean of the log of asset price of i
        /// cov[i]          := weighted sum of the covariances between component i and component j (for all j)
        /// sigmaSquaredX   := volatility squared of the geometric approximation of the basket
        /// muX             := mean of the log of the basket approximation
        /// </remarks>
        protected void GetConditionalExpectationVolatilities(Vector[] volatilities, Vector[] expiryVolatilities, Vector[] resetVolatilities, Vector[] fxVolatilities, Vector[] fxExpiryVolatilities, Vector[] fxResetVolatilities, double t, Vector strike, double tExpiry, bool[] isCompo)
        {
            Vector[] omega                  = new Vector[Count];
            Vector[] sigmaY                 = new Vector[Count];
            Vector[] muY                    = new Vector[Count];
            Vector[] cov                    = new Vector[Count];
            Vector[] componentSpot          = new Vector[Count];
            Vector[] componentForwardPrice  = new Vector[Count];
            Vector[] componentLocalStrike   = new Vector[Count];

            using (var cache = Vector.Cache(NumScenarios))
            {
                Vector sigmaSquaredX            = cache.GetClear();
                Vector muX                      = cache.GetClear();
                Vector sumOfLocalStrikes        = cache.GetClear();
                Vector sumOfAdjustedWeights     = cache.GetClear();

                for (int assetIndex = 0; assetIndex < Count; ++assetIndex)
                {
                    omega[assetIndex]                   = cache.Get();
                    sigmaY[assetIndex]                  = cache.Get();
                    muY[assetIndex]                     = cache.Get();
                    cov[assetIndex]                     = cache.Get();
                    componentSpot[assetIndex]           = cache.Get();
                    componentForwardPrice[assetIndex]   = cache.Get();
                    componentLocalStrike[assetIndex]    = cache.Get();

                    GetWeightedComponentSpotPrice(componentSpot[assetIndex], assetIndex, t);
                    GetWeightedComponentForwardPrice(componentForwardPrice[assetIndex], assetIndex, t, tExpiry);
                    GetComponentWeight(omega[assetIndex], assetIndex);

                    // ATM vol of each component
                    GetComponentVolatility(sigmaY[assetIndex], expiryVolatilities[assetIndex], resetVolatilities[assetIndex], assetIndex, t, componentSpot[assetIndex], componentSpot[assetIndex], tExpiry);

                    // Mean of each component
                    GetComponentMean(muY[assetIndex], componentForwardPrice[assetIndex], omega[assetIndex], sigmaY[assetIndex]);

                    sumOfAdjustedWeights.Add(omega[assetIndex]);
                }

                // Mean and vol of the basket
                for (int assetIndex = 0; assetIndex < Count; ++assetIndex)
                {
                    muX.Add(omega[assetIndex] * muY[assetIndex]);

                    GetWeightedSumOfCovariances(cov[assetIndex], t, tExpiry, omega, sigmaY, assetIndex, expiryVolatilities, resetVolatilities, fxVolatilities, fxExpiryVolatilities, fxResetVolatilities, isCompo);
                    sigmaSquaredX.Add(omega[assetIndex] * cov[assetIndex]);
                }

                Vector adjustedStrike = cache.Get(sumOfAdjustedWeights * VectorMath.Log(strike / sumOfAdjustedWeights));

                for (int assetIndex = 0; assetIndex < Count; ++assetIndex)
                {
                    GetLocalStrike(componentLocalStrike[assetIndex], componentForwardPrice[assetIndex], cov[assetIndex], sigmaSquaredX, muX, adjustedStrike);
                    sumOfLocalStrikes.Add(componentLocalStrike[assetIndex]);
                }

                Vector multiplier = cache.Get(strike / sumOfLocalStrikes);

                for (int assetIndex = 0; assetIndex < Count; ++assetIndex)
                {
                    GetComponentVolatility(volatilities[assetIndex], expiryVolatilities[assetIndex], resetVolatilities[assetIndex], assetIndex, t, componentSpot[assetIndex], cache.Get(multiplier * componentLocalStrike[assetIndex]), tExpiry);
                }
            }
        }

        /// <summary>
        /// Volatility of each basket component at each date with strike used in the volatility surface based on a conditional expectation.
        /// </summary>
        /// <remarks>
        /// Setting the value of the cost of carry term (b) results in:
        /// omega[i]        := adjusted weight of component i
        /// sigmaY[p][i]    := volatility of component i at time tp
        /// muY[p][i]       := mean of the log of asset price of i at time tp
        /// cov[p][i]       := weighted sum of the covariances between component i at time tp and the other components at all times
        /// sigmaSquaredX   := volatility squared of the geometric approximation of the asian basket
        /// muX             := mean of the log of the asian basket approximation
        /// </remarks>
        protected void GetConditionalExpectationAsianVolatilities(Vector[][] volatilities, Vector[][] expiryVolatilities, Vector[] resetVolatilities, Vector[][] fxVolatilities, Vector[][] fxExpiryVolatilities, Vector[] fxResetVolatilities, double t, Vector strike, double[] sampleTimes, double[] sampleWeights, bool[] isCompo)
        {
            int nSamples = sampleTimes.GetLength(0);
            Vector[] omega                      = new Vector[Count];
            Vector[] componentSpot              = new Vector[Count];
            Vector[][] sigmaY                   = new Vector[nSamples][];
            Vector[][] muY                      = new Vector[nSamples][];
            Vector[][] cov                      = new Vector[nSamples][];
            Vector[][] componentForwardPrice    = new Vector[nSamples][];
            Vector[][] componentLocalStrike     = new Vector[nSamples][];

            using (var cache = Vector.Cache(NumScenarios))
            {
                Vector sigmaSquaredX            = cache.GetClear();
                Vector muX                      = cache.GetClear();
                Vector sumOfLocalStrikes        = cache.GetClear();
                Vector sumOfComponentWeights    = cache.GetClear();
                Vector sumOfSampleWeights       = cache.GetClear();

                for (int assetIndex = 0; assetIndex < Count; ++assetIndex)
                {
                    omega[assetIndex]           = cache.Get();
                    componentSpot[assetIndex]   = cache.Get();

                    GetComponentWeight(omega[assetIndex], assetIndex);
                    GetWeightedComponentSpotPrice(componentSpot[assetIndex], assetIndex, t);
                    sumOfComponentWeights.Add(omega[assetIndex]);
                }

                for (int samplingDate = 0; samplingDate < nSamples; ++samplingDate)
                {
                    sigmaY[samplingDate]                    = new Vector[Count];
                    muY[samplingDate]                       = new Vector[Count];
                    cov[samplingDate]                       = new Vector[Count];
                    componentForwardPrice[samplingDate]     = new Vector[Count];
                    componentLocalStrike[samplingDate]      = new Vector[Count];

                    for (int assetIndex = 0; assetIndex < Count; ++assetIndex)
                    {
                        cov[samplingDate][assetIndex]                       = cache.Get();
                        sigmaY[samplingDate][assetIndex]                    = cache.Get();
                        componentForwardPrice[samplingDate][assetIndex]     = cache.Get();
                        muY[samplingDate][assetIndex]                       = cache.Get();
                        componentLocalStrike[samplingDate][assetIndex]      = cache.Get();
                        componentForwardPrice[samplingDate][assetIndex]     = cache.Get();
                        muY[samplingDate][assetIndex]                       = cache.Get();

                        GetWeightedComponentForwardPrice(componentForwardPrice[samplingDate][assetIndex], assetIndex, t, sampleTimes[samplingDate]);

                        // ATM vol of each component
                        GetComponentVolatility(sigmaY[samplingDate][assetIndex], expiryVolatilities[samplingDate][assetIndex], resetVolatilities[assetIndex], assetIndex, t, componentSpot[assetIndex], componentSpot[assetIndex], sampleTimes[samplingDate]);

                        // Mean of each component
                        GetComponentMean(muY[samplingDate][assetIndex], componentForwardPrice[samplingDate][assetIndex], omega[assetIndex], sigmaY[samplingDate][assetIndex]);
                    }

                    sumOfSampleWeights.Add(sampleWeights[samplingDate]);
                }

                // Mean and vol of the basket
                for (int samplingDate = 0; samplingDate < nSamples; ++samplingDate)
                {
                    Vector partialSum = cache.GetClear();

                    for (int outerLoopIndex = 0; outerLoopIndex < Count; ++outerLoopIndex)
                    {
                        muX.Add(omega[outerLoopIndex] * sampleWeights[samplingDate] * muY[samplingDate][outerLoopIndex]);

                        WeightedSumOfCovariancesAsian(cov[samplingDate][outerLoopIndex], t, sampleTimes, sampleWeights, omega, sigmaY, outerLoopIndex, samplingDate, expiryVolatilities, resetVolatilities, fxVolatilities, fxExpiryVolatilities, fxResetVolatilities, isCompo);
                        partialSum.Add(omega[outerLoopIndex] * cov[samplingDate][outerLoopIndex]);
                    }

                    sigmaSquaredX.Add(partialSum * sampleWeights[samplingDate]);
                }

                // We handle negative strikes by flooring the strike at a tiny positive value because we need to calculate a log normal equivalent strike to look up the volatility for each name.
                Vector strikeIsFloored = cache.Get(strike < CalcUtils.TINY);
                Vector flooredStrike = cache.Get(VectorMath.Max(CalcUtils.TINY, strike));
                Vector adjustedStrike = cache.Get((sumOfSampleWeights * sumOfComponentWeights) * VectorMath.Log(flooredStrike / sumOfComponentWeights));

                for (int samplingDate = 0; samplingDate < nSamples; ++samplingDate)
                {
                    for (int assetIndex = 0; assetIndex < Count; ++assetIndex)
                    {
                        GetLocalStrike(componentLocalStrike[samplingDate][assetIndex], componentForwardPrice[samplingDate][assetIndex], cov[samplingDate][assetIndex], sigmaSquaredX, muX, adjustedStrike);
                        sumOfLocalStrikes.Add(sampleWeights[samplingDate] * componentLocalStrike[samplingDate][assetIndex]);
                    }
                }

                Vector multiplier = cache.Get(flooredStrike * sumOfSampleWeights / sumOfLocalStrikes);

                for (int assetIndex = 0; assetIndex < Count; ++assetIndex)
                {
                    for (int samplingDate = 0; samplingDate < nSamples; ++samplingDate)
                    {
                        using (var cacheInner = Vector.Cache(NumScenarios))
                        {
                            // get component volatility
                            Vector localStrikeForComponent = cacheInner.Get(multiplier * componentLocalStrike[samplingDate][assetIndex]);

                            localStrikeForComponent.AssignConditional(strikeIsFloored, CalcUtils.TINY, VectorMath.Max(localStrikeForComponent, CalcUtils.TINY));

                            GetComponentVolatility(volatilities[samplingDate][assetIndex], expiryVolatilities[samplingDate][assetIndex], resetVolatilities[assetIndex], assetIndex, t, componentSpot[assetIndex], localStrikeForComponent, sampleTimes[samplingDate]);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Component spot price or gross return at time t multiplied by units.
        /// </summary>
        protected virtual void GetWeightedComponentSpotPrice(Vector spotPrice, int componentIndex, double t)
        {
            spotPrice.Assign(fPrices[componentIndex].Get(t) * this[componentIndex].Units);

            if (this[componentIndex].IsCompo())
                spotPrice.Assign(spotPrice / fPayoffCcy.Get(t));
            else
                spotPrice.Assign(spotPrice / fFxRates[componentIndex].Get(t));
        }

        /// <summary>
        /// Solve the three moment matching system for the Asian basket case.
        /// </summary>
        /// <remarks>
        /// In the Asian case, fStDev is time dependent (the volatility of the basket is fStDev, not fStdDev * sqrt(T)).
        /// In the case that strike is less than TINY we will value the option by isCall * DF(tExp) * (forwardPrice - strike) 
        /// so we return weighted average forwardPrice, shift = 0 and vol = 0.
        /// </remarks>
        protected void SolveThreeMomentEquationsAsian(Vector forwardPrice, Vector vol, Vector shift, double t, Vector strike, double sumAllSampleWeights, double[] sampleTimes, double[] sampleWeights)
        {
            int nSamples = sampleTimes.GetLength(0);

            using (var cache = Vector.Cache(NumScenarios))
            {
                var weightedForwardPrices = new Vector[nSamples][];
                var expCovariances        = new VectorMatrix[nSamples];

                for (int samplingDateIndex = 0; samplingDateIndex < nSamples; ++samplingDateIndex)
                {
                    weightedForwardPrices[samplingDateIndex] = new Vector[Count];

                    for (int assetIndex = 0; assetIndex < Count; ++assetIndex)
                        weightedForwardPrices[samplingDateIndex][assetIndex] = cache.Get();

                    expCovariances[samplingDateIndex] = new VectorMatrix(Count, Count, NumScenarios, VectorAllocation.AllocateFromCache(cache));
                }

                InitialiseMomentAsianVariables(t, strike, sampleTimes, sampleWeights, weightedForwardPrices, expCovariances);

                Vector m1     = cache.GetClear();
                Vector m2     = cache.GetClear();
                Vector m3     = cache.GetClear();

                FirstMomentAsian(m1, sumAllSampleWeights, sampleWeights, weightedForwardPrices);
                SecondMomentAsian(m2, sumAllSampleWeights, sampleWeights, weightedForwardPrices, expCovariances);
                ThirdMomentAsian(m3, sumAllSampleWeights, sampleWeights, weightedForwardPrices, expCovariances);

                MomentMatchingAlgorithm.MomentMatching(shift, forwardPrice, vol, m1, m2, m3, MomentMatchingMethod.Three_Moment_Shifted_Log_Normal);
            }
        }

        /// <summary>
        /// Basket spot price at time t.
        /// </summary>
        private VectorInter SpotPrice(double t)
        {
            VectorInter v = VectorInter.Get(NumScenarios);
            SpotPrice(v.V, t);
            return v;
        }

        /// <summary>
        /// Third moment of the basket.
        /// </summary>
        private void ThirdMoment(Vector vout, Vector[] weightedForwardPrices, VectorMatrix expCovariances)
        {
            using (var cache = Vector.Cache(NumScenarios))
            {
                Vector sumDifferentIndices       = cache.GetClear();
                Vector sumTwoIndenticalIndices   = cache.GetClear();
                Vector sumThreeIndenticalIndices = cache.GetClear();
                Vector factor = cache.Get();

                for (int assetIndex1 = 0; assetIndex1 < Count; ++assetIndex1)
                {
                    factor.Assign(weightedForwardPrices[assetIndex1] * expCovariances[assetIndex1, assetIndex1]);
                    sumThreeIndenticalIndices.Add(factor * factor * factor);

                    for (int assetIndex2 = 0; assetIndex2 < assetIndex1; ++assetIndex2)
                    {
                        sumTwoIndenticalIndices.Add(weightedForwardPrices[assetIndex1] * weightedForwardPrices[assetIndex2] * expCovariances[assetIndex1, assetIndex2] * expCovariances[assetIndex1, assetIndex2] * 
                            (weightedForwardPrices[assetIndex2] * expCovariances[assetIndex2, assetIndex2] + weightedForwardPrices[assetIndex1] * expCovariances[assetIndex1, assetIndex1]));

                        for (int assetIndex3 = 0; assetIndex3 < assetIndex2; ++assetIndex3)
                        {
                            sumDifferentIndices.Add(weightedForwardPrices[assetIndex1] * weightedForwardPrices[assetIndex2] * weightedForwardPrices[assetIndex3] * 
                                expCovariances[assetIndex1, assetIndex2] * expCovariances[assetIndex1, assetIndex3] * expCovariances[assetIndex2, assetIndex3]);
                        }
                    }
                }

                sumTwoIndenticalIndices.MultiplyBy(3.0); // 3 permutations
                sumDifferentIndices.MultiplyBy(6.0); // 6 permutations

                vout.Assign(sumThreeIndenticalIndices + sumDifferentIndices + sumTwoIndenticalIndices);
            }
        }

        /// <summary>
        /// Solves the three moment matching system and stores calculation variables.
        /// </summary>
        /// <remarks>
        /// This method is only called once per valuation date.
        /// Contrary to the Asian basket case, fStDev is not time dependent (the volatility of the basket is fStDev * sqrt(T)).
        /// </remarks>
        private void SolveThreeMomentEquations(double t, Vector strike, double tExpiry)
        {
            if (fShift == null)
            {
                fStrike         = Vector.Create(NumScenarios);
                fForwardPrice   = Vector.Create(NumScenarios);
                fStDev          = Vector.Create(NumScenarios);
                fShift          = Vector.Create(NumScenarios);
            }

            using (var cache = Vector.Cache(NumScenarios))
            {
                double tau;
                GetPeriod(t, tExpiry, out tau);

                if (Count == 0 || tau <= 0)
                {
                    fForwardPrice.Assign(0);
                    fStDev.Assign(0);
                    fShift.Assign(0);
                    return;
                }

                var weightedForwardPrices = new List<Vector>(Count);
                var covariance            = new VectorMatrix(Count, Count, NumScenarios, VectorAllocation.AllocateFromCache(cache));

                for (int assetIndex = 0; assetIndex < Count; ++assetIndex)
                    weightedForwardPrices.Add(cache.Get());

                InitialiseMomentVariables(t, strike, tExpiry, weightedForwardPrices, covariance);

                MomentMatchingAlgorithm.MomentMatching(fShift, fForwardPrice, fStDev, weightedForwardPrices.ToList(), covariance, MomentMatchingMethod.Three_Moment_Shifted_Log_Normal);
                fStDev.MultiplyBy(tau >= CalcUtils.MinTime ? 1.0 / Math.Sqrt(tau) : 0.0);

                fCurrentTime = t;
                fTimeExpiry = tExpiry;
                fStrike.Assign(strike);
                fIsThreeMomentEquationsSolved = true;
            }
        }

        /// <summary>
        /// Ensures the 3 moment equations are only solved once per valuation date.
        /// </summary>
        /// /// <remarks>Solves three-moment matching equations if they have not yet been solved for this valuation date.
        /// Otherwise, uses stored variables.</remarks>
        private void EnsureThreeMomentEquationsSolved(double t, Vector strike, double tExpiry)
        {
            if (!(fIsThreeMomentEquationsSolved && CalcUtils.IsTiny(t - fCurrentTime) && CalcUtils.IsTiny(tExpiry - fTimeExpiry) && fStrike != null))
            {
                SolveThreeMomentEquations(t, strike, tExpiry);
            }
            else
            {
                using (var cache = Vector.Cache(NumScenarios))
                {
                    Vector commpareMoneyness = cache.Get(fStrike - strike);
                    double res;
                    if (!(commpareMoneyness.AllElementsTheSame(out res) && CalcUtils.IsTiny(res)))
                        SolveThreeMomentEquations(t, strike, tExpiry);
                }
            }
        }

        /// <summary>
        /// Weighted sum of the covariance between a given component at a given date and the other components of an Asian basket at each date.
        /// </summary>
        /// <remarks> Should be used when the selected implied volatility method is conditional expectation.  </remarks>
        private void WeightedSumOfCovariancesAsian(Vector weightedSum, double t, double[] sampleTimes, double[] sampleWeights, Vector[] componentWeightInSingleBasket, Vector[][] volatilities, int outerLoopIndex, int referenceIndexTime, Vector[][] expiryVolatilities, Vector[] resetVolatilities, Vector[][] fxVolatilities, Vector[][] fxExpiryVolatilities, Vector[] fxResetVolatilities, bool[] isCompo)
        {
            int nSamples = sampleWeights.GetLength(0);

            using (var cache = Vector.CacheLike(weightedSum))
            {
                weightedSum.Assign(0.0);
                Vector intermediateSum = cache.Get();

                for (int samplingDate = 0; samplingDate < nSamples; ++samplingDate)
                {
                    int minIndex = Math.Min(samplingDate, referenceIndexTime);
                    GetWeightedSumOfCovariances(intermediateSum, t, sampleTimes[minIndex], componentWeightInSingleBasket, volatilities[minIndex], outerLoopIndex, expiryVolatilities[minIndex], resetVolatilities, fxVolatilities[minIndex], fxExpiryVolatilities[minIndex], fxResetVolatilities, isCompo);
                    weightedSum.Add(intermediateSum * sampleWeights[samplingDate]);
                }
            }
        }

        /// <summary>
        /// Weighted sum of the covariance between a given component and the other components of a basket.
        /// </summary>
        /// <remarks> Should be used when the selected implied volatility method is conditional expectation.</remarks>
        private void GetWeightedSumOfCovariances(Vector weightedSum, double t, double tExpiry, Vector[] weightsToApply, Vector[] volatilities, int outerLoopIndex, Vector[] expiryVolatilities, Vector[] resetVolatilities, Vector[] fxVolatilities, Vector[] fxExpiryVolatilities, Vector[] fxResetVolatilities, bool[] isCompo)
        {
            using (var cache = Vector.CacheLike(weightedSum))
            {
                Vector covariance = cache.Get();
                weightedSum.Assign(0.0);

                for (int innerLoopIndex = 0; innerLoopIndex < Count; ++innerLoopIndex)
                {
                    GetCovariance(covariance, volatilities[outerLoopIndex], volatilities[innerLoopIndex], fxVolatilities[outerLoopIndex], fxVolatilities[innerLoopIndex],
                        expiryVolatilities[outerLoopIndex], expiryVolatilities[innerLoopIndex], resetVolatilities[outerLoopIndex], resetVolatilities[innerLoopIndex],
                        fxExpiryVolatilities[outerLoopIndex], fxExpiryVolatilities[innerLoopIndex], fxResetVolatilities[outerLoopIndex], fxResetVolatilities[innerLoopIndex],
                        outerLoopIndex, innerLoopIndex, t, tExpiry, isCompo[outerLoopIndex], isCompo[innerLoopIndex]);

                    weightedSum.Add(weightsToApply[innerLoopIndex] * covariance);
                }
            }
        }

        /// <summary>
        /// Get the mean of the log price of a component.
        /// </summary>
        private void GetComponentMean(Vector muY, Vector componentForwardPrice, Vector omega, Vector sigmaY)
        {
            muY.Assign(VectorMath.Log(componentForwardPrice / omega) - sigmaY * sigmaY / 2);
        }

        /// <summary>
        /// Get the local strike of a component based on a conditional expectation approach.
        /// </summary>
        /// <remarks> The local strike is unconstrained. </remarks>
        private void GetLocalStrike(Vector componentLocalStrike, Vector componentForwardPrice, Vector cov, Vector sigmaSquaredX, Vector muX, Vector adjustedStrike)
        {
            componentLocalStrike.Assign(componentForwardPrice * VectorMath.Exp(cov / sigmaSquaredX * (adjustedStrike - muX - cov / 2)));
        }

        /// <summary>
        /// Initialise the variables (forward prices and expCovariances) needed to calculate the three moments in the Asian case.
        /// </summary>
        private void InitialiseMomentAsianVariables(double t, Vector strike, double[] sampleTimes, double[] sampleWeights, Vector[][] weightedForwardPrices, VectorMatrix[] expCovariances)
        {
            int nSamples = sampleTimes.GetLength(0);
            bool[] isCompo = new bool[Count];
            Vector[] componentResetVolatilities         = new Vector[Count];
            Vector[] fxResetVolatilities                = new Vector[Count];
            Vector[][] volatilities                     = new Vector[nSamples][];
            Vector[][] fxVolatilities                   = new Vector[nSamples][];
            Vector[][] componentExpiryVolatilities      = new Vector[nSamples][];
            Vector[][] fxExpiryVolatilities             = new Vector[nSamples][];

            using (var cache = Vector.Cache(NumScenarios))
            {
                for (int samplingDate = 0; samplingDate < nSamples; ++samplingDate)
                {
                    volatilities[samplingDate]                  = new Vector[Count];
                    fxVolatilities[samplingDate]                = new Vector[Count];
                    componentExpiryVolatilities[samplingDate]   = new Vector[Count];
                    fxExpiryVolatilities[samplingDate]          = new Vector[Count];

                    for (int assetIndex = 0; assetIndex < Count; ++assetIndex)
                    {
                        componentResetVolatilities[assetIndex]                  = cache.Get();
                        fxResetVolatilities[assetIndex]                         = cache.Get();
                        volatilities[samplingDate][assetIndex]                  = cache.Get();
                        fxVolatilities[samplingDate][assetIndex]                = cache.Get();
                        componentExpiryVolatilities[samplingDate][assetIndex]   = cache.Get();
                        fxExpiryVolatilities[samplingDate][assetIndex]          = cache.Get();

                        InitialiseComponentForwardPricesFXVol(t, sampleTimes[samplingDate], assetIndex, weightedForwardPrices[samplingDate][assetIndex], fxVolatilities[samplingDate][assetIndex], fxResetVolatilities[assetIndex], fxExpiryVolatilities[samplingDate][assetIndex], ref isCompo[assetIndex]);
                    }
                }

                GetAsianVolatilities(volatilities, t, sampleTimes, sampleWeights, strike, fxVolatilities, componentExpiryVolatilities, componentResetVolatilities, fxExpiryVolatilities, fxResetVolatilities, isCompo);

                for (int samplingDate = 0; samplingDate < nSamples; ++samplingDate)
                {
                    GetMatrixOfCovariances(expCovariances[samplingDate], t, sampleTimes[samplingDate], volatilities[samplingDate], fxVolatilities[samplingDate], componentResetVolatilities, componentExpiryVolatilities[samplingDate], fxResetVolatilities, fxExpiryVolatilities[samplingDate], isCompo);

                    // In GetMatrixOfCovariances(...) it is guaranteed that expCovariances[samplingDate][i, j] and expCovariances[samplingDate][j, i] reference the same vector object.
                    for (int i = 0; i < expCovariances[samplingDate].NumRows; i++)
                        for (int j = 0; j <= i; j++)
                            expCovariances[samplingDate][i, j].AssignExp(expCovariances[samplingDate][i, j]);
                }
            }
        }

        /// <summary>
        /// Get the volatility of each component of the Asian basket.
        /// </summary>
        private void GetAsianVolatilities(Vector[][] volatilities, double t, double[] sampleTimes, double[] sampleWeights, Vector strike, Vector[][] fxVolatilities, Vector[][] componentExpiryVolatilities, Vector[] componentResetVolatilities, Vector[][] fxExpiryVolatilities, Vector[] fxResetVolatilities, bool[] isCompo)
        {
            if (ImpliedVolatilityMethod == ImpliedVolatilityMethodStrike.Conditional_Strike)
            {
                GetConditionalExpectationAsianVolatilities(volatilities, componentExpiryVolatilities, componentResetVolatilities, fxVolatilities, fxExpiryVolatilities, fxResetVolatilities, t, strike, sampleTimes, sampleWeights, isCompo);
            }
            else
            {
                int nSamples = sampleTimes.GetLength(0);
                for (int samplingDate = 0; samplingDate < nSamples; ++samplingDate)
                {
                    GetWeightedAverageVolatilities(volatilities[samplingDate], t, sampleTimes[samplingDate], componentExpiryVolatilities[samplingDate], componentResetVolatilities, strike);
                }
            }
        }

        /// <summary>
        /// First moment of the Asian basket.
        /// </summary>
        private void FirstMomentAsian(Vector vout, double sumAllSampleWeights, double[] sampleWeights, Vector[][] weightedForwardPrices)
        {
            int nSamples = sampleWeights.GetLength(0);

            for (int samplingDateIndex = 0; samplingDateIndex < nSamples; ++samplingDateIndex)
            {
                for (int assetIndex = 0; assetIndex < Count; ++assetIndex)
                {
                    vout.Add(sampleWeights[samplingDateIndex] * weightedForwardPrices[samplingDateIndex][assetIndex]);
                }
            }

            vout.MultiplyBy(1.0 / sumAllSampleWeights);
        }

        /// <summary>
        /// Second moment of the Asian basket.
        /// </summary>
        private void SecondMomentAsian(Vector vout, double sumAllSampleWeights, double[] sampleWeights, Vector[][] weightedForwardPrices, VectorMatrix[] expCovariances)
        {
            int nSamples = sampleWeights.GetLength(0);

            using (var cache = Vector.Cache(NumScenarios))
            {
                Vector sumDifferentIndices  = cache.GetClear();
                Vector sumIndenticalIndices = cache.GetClear();

                for (int sampleIndexP = 0; sampleIndexP < nSamples; ++sampleIndexP)
                {
                    sumIndenticalIndices.Add(SecondMomentAsianHelper(sampleWeights, sampleIndexP, sampleIndexP, sampleIndexP, weightedForwardPrices, expCovariances));

                    for (int sampleIndexQ = 0; sampleIndexQ < sampleIndexP; ++sampleIndexQ)
                    {
                        sumDifferentIndices.Add(SecondMomentAsianHelper(sampleWeights, sampleIndexP, sampleIndexQ, sampleIndexQ, weightedForwardPrices, expCovariances));
                    }
                }

                sumDifferentIndices.MultiplyBy(2.0); // 2 permutations

                vout.Assign((sumDifferentIndices + sumIndenticalIndices) / (sumAllSampleWeights * sumAllSampleWeights));
            }
        }

        /// <summary>
        /// Compute the two nested loops that loop over the asset indices.
        /// </summary>
        private void SecondMomentAsianHelper(Vector vout, double[] sampleWeights, int sampleIndexP, int sampleIndexQ, int minTimePQIndex, Vector[][] weightedForwardPrices, VectorMatrix[] expCovariances)
        {
            using (var cache = Vector.Cache(NumScenarios))
            {
                Vector sum = cache.GetClear();

                for (int assetIndex1 = 0; assetIndex1 < Count; ++assetIndex1)
                {
                    for (int assetIndex2 = 0; assetIndex2 < Count; ++assetIndex2)
                    {
                        sum.Add(weightedForwardPrices[sampleIndexP][assetIndex1] * weightedForwardPrices[sampleIndexQ][assetIndex2] * expCovariances[minTimePQIndex][assetIndex1, assetIndex2]);
                    }
                }

                vout.Assign(sampleWeights[sampleIndexP] * sampleWeights[sampleIndexQ] * sum);
            }
        }

        /// <summary>
        /// Compute the two nested loops that loop over the asset indices.
        /// </summary>
        private VectorInter SecondMomentAsianHelper(double[] sampleWeights, int sampleIndexP, int sampleIndexQ, int minTimePQIndex, Vector[][] weightedForwardPrices, VectorMatrix[] expCovariances)
        {
            VectorInter v = VectorInter.Get(NumScenarios);
            SecondMomentAsianHelper(v.V, sampleWeights, sampleIndexP, sampleIndexQ, minTimePQIndex, weightedForwardPrices, expCovariances);
            return v;
        }

        /// <summary>
        /// Third moment of the Asian basket.
        /// </summary>
        private void ThirdMomentAsian(Vector vout, double sumAllSampleWeights, double[] sampleWeights, Vector[][] weightedForwardPrices, VectorMatrix[] expCovariances)
        {
            int nSamples = sampleWeights.GetLength(0);

            using (var cache = Vector.Cache(NumScenarios))
            {
                Vector sumDifferentIndices          = cache.GetClear();
                Vector sumTwoIndenticalIndices      = cache.GetClear();
                Vector sumThreeIndenticalIndices    = cache.GetClear();

                for (int sampleIndexP = 0; sampleIndexP < nSamples; ++sampleIndexP)
                {
                    sumThreeIndenticalIndices.Add(ThirdMomentAsianHelper(sampleWeights, sampleIndexP, sampleIndexP, sampleIndexP, sampleIndexP, sampleIndexP, sampleIndexP, weightedForwardPrices, expCovariances));

                    for (int sampleIndexQ = 0; sampleIndexQ < sampleIndexP; ++sampleIndexQ)
                    {
                        sumTwoIndenticalIndices.Add(ThirdMomentAsianHelper(sampleWeights, sampleIndexP, sampleIndexQ, sampleIndexP, sampleIndexQ, sampleIndexP, sampleIndexQ, weightedForwardPrices, expCovariances));
                        sumTwoIndenticalIndices.Add(ThirdMomentAsianHelper(sampleWeights, sampleIndexP, sampleIndexQ, sampleIndexQ, sampleIndexQ, sampleIndexQ, sampleIndexQ, weightedForwardPrices, expCovariances));

                        for (int sampleIndexR = 0; sampleIndexR < sampleIndexQ; ++sampleIndexR)
                        {
                            sumDifferentIndices.Add(ThirdMomentAsianHelper(sampleWeights, sampleIndexP, sampleIndexQ, sampleIndexR, sampleIndexQ, sampleIndexR, sampleIndexR, weightedForwardPrices, expCovariances));
                        }
                    }
                }

                sumTwoIndenticalIndices.MultiplyBy(3.0);    // 3 permuations
                sumDifferentIndices.MultiplyBy(6.0);        // 6 permuations

                vout.Assign((sumThreeIndenticalIndices + sumTwoIndenticalIndices + sumDifferentIndices) / (sumAllSampleWeights * sumAllSampleWeights * sumAllSampleWeights));
            }
        }

        /// <summary>
        /// Compute the three nested loops that loop over the asset indices.
        /// </summary>
        private void ThirdMomentAsianHelper(Vector vout, double[] sampleWeights, int sampleIndexP, int sampleIndexQ, int sampleIndexR, int minTimePQIndex, int minTimePRIndex, int minTimeQRIndex, Vector[][] weightedForwardPrices, VectorMatrix[] expCovariances)
        {
            using (var cache = Vector.Cache(NumScenarios))
            {
                Vector sum = cache.GetClear();

                for (int assetIndex1 = 0; assetIndex1 < Count; ++assetIndex1)
                {
                    for (int assetIndex2 = 0; assetIndex2 < Count; ++assetIndex2)
                    {
                        for (int assetIndex3 = 0; assetIndex3 < Count; ++assetIndex3)
                        {
                            sum.Add(weightedForwardPrices[sampleIndexP][assetIndex1] * weightedForwardPrices[sampleIndexQ][assetIndex2] * weightedForwardPrices[sampleIndexR][assetIndex3] * 
                                expCovariances[minTimePQIndex][assetIndex1, assetIndex2] * expCovariances[minTimePRIndex][assetIndex1, assetIndex3] * expCovariances[minTimeQRIndex][assetIndex2, assetIndex3]);
                        }
                    }
                }

                vout.Assign((sampleWeights[sampleIndexP] * sampleWeights[sampleIndexQ] * sampleWeights[sampleIndexR]) * sum);
            }
        }

        /// <summary>
        /// Compute the three nested loops that loop over the asset indices.
        /// </summary>
        private VectorInter ThirdMomentAsianHelper(double[] sampleWeights, int sampleIndexP, int sampleIndexQ, int sampleIndexR, int minTimePQIndex, int minTimePRIndex, int minTimeQRIndex, Vector[][] weightedForwardPrices, VectorMatrix[] expCovariances)
        {
            VectorInter v = VectorInter.Get(NumScenarios);
            ThirdMomentAsianHelper(v.V, sampleWeights, sampleIndexP, sampleIndexQ, sampleIndexR, minTimePQIndex, minTimePRIndex, minTimeQRIndex, weightedForwardPrices, expCovariances);
            return v;
        }
    }

    /// <summary>
    /// Basket pricer for equities and commodities.
    /// </summary>
    /// <typeparam name="TPrice">The type of the price factor.</typeparam>
    /// <typeparam name="TComponent">The type of the basket component.</typeparam>
    /// <typeparam name="TVol">The type of the volatility price factor.</typeparam>
    [Serializable]
    public abstract class AssetBasketPricer<TPrice, TComponent, TVol> : AssetFXBasketPricer<TPrice, TComponent>
        where TPrice : class, ICashAndCarryPrice
        where TComponent : UnitTradedBasketComponent, IQuantoCompoBasketComponent, new()
        where TVol : class, IAssetPriceVol
    {
        /// <summary>
        /// Initializes a new instance of the AssetBasketPricer class.
        /// </summary>
        protected AssetBasketPricer(BasketQuantoCompoComponents<TComponent> other)
            : base(other)
        {
        }

        /// <summary>
        /// Cache all the factors associated with the basket. This should be called in PreValue().
        /// </summary>
        public override void GetFactors(PriceFactorList factors, string payoffCcy, bool needCompoFxVol, bool needQuantoFxVol)
        {
            base.GetFactors(factors, payoffCcy, needCompoFxVol, needQuantoFxVol);

            for (int i = 0; i < Count; i++)
            {
                if (NeedVol(this[i]))
                {
                    fVols.Add(factors.GetInterface<TVol>(this[i].Asset, this[i].Currency));
                    fFxVolatilities[i] = this[i].Currency != payoffCcy ? FXVolHelper.Get(factors, this[i].Currency, payoffCcy) : null;
                }
                else
                {
                    fVols.Add(null);
                    fFxVolatilities[i] = null;
                }
            }
        }

        /// <summary>
        /// Returns true if volatility of component is reqired for pricing.
        /// </summary>
        protected virtual bool NeedVol(TComponent component)
        {
            return true;
        }
    }

    /// <summary>
    /// Basket pricer for forward market products energy.
    /// </summary>
    /// <typeparam name="TEnergyBasketComponent">The type of the energy basket component.</typeparam>
    [Serializable]
    public class EnergyBasketPricesPricer<TEnergyBasketComponent> : BasketPricer<IReferencePrice, TEnergyBasketComponent>, IEnergyBasketPricer
        where TEnergyBasketComponent : EnergyBasketPricesComponent, new()
    {
        [NonSerialized]
        protected CorrelationHelper[][] fCompoAssetFxCorrelations = null; // This is analogous to fAssetFxCorrelations, which is the correlation used by quanto asset/currency pairs. 

        [NonSerialized]
        protected FXVolHelper[] fCompoFxVolatilities = null;              // This is analogous to fFxVolatilities, but instead of FX vols between component currency and payoff currency, it's FX vols between component currency and component asset currency. 

        [NonSerialized]
        protected List<ReferenceVol> fVols = null;

        [NonSerialized]
        protected List<IFxRate> fComponentAssetFxRates = null;

       [NonSerialized]
        protected List<IFxRate> fComponentFxRates = null;

        [NonSerialized]
        protected CurrSamplingPoint fCurrSamplingPoint;

        protected int fOffset = 0;

        protected bool fFxAvg = false;

        /// <summary>
        /// Initializes a new instance of the EnergyBasketPricesPricer class.
        /// </summary>
        public EnergyBasketPricesPricer(BasketQuantoCompoComponents<TEnergyBasketComponent> other, int offset, bool fxAvg)
            : base(other)
        {
            fFxAvg  = fxAvg;
            fOffset = offset;
        }

        /// <summary>
        /// Returns the asset currency of the basket when viewing the basket as a single reference price.
        /// </summary>
        public string AssetCurrency()
        {
            if (fFxAvg)
                return fPrices[0].DomesticCurrency(); // Implicit assumption is that all energies of the basket have the same currency.
            else
                return fPayoffCcy.FactorCurrency();
        }

        /// <summary>
        /// Returns the currency of the basket when viewing the basket as a single reference price, akin to "Currency" attribute of an Energy Cap.
        /// </summary>
        public string BasketCurrency()
        {
            if (fFxAvg)
                return this[0].Currency; // Implicit assumption is that all basket components have the same currency.
            else
                return fPayoffCcy.FactorCurrency();
        }

        /// <summary>
        /// Cache all the factors associated with the basket. This should be called in PreValue().
        /// </summary>
        public override void GetFactors(PriceFactorList factors, string payoffCcy, bool needCompoFxVol, bool needQuantoFxVol)
        {
            base.GetFactors(factors, payoffCcy, needCompoFxVol, needQuantoFxVol);
            fVols                     = new List<ReferenceVol>();
            fComponentAssetFxRates    = new List<IFxRate>();
            fComponentFxRates         = new List<IFxRate>();
            fCompoAssetFxCorrelations = new CorrelationHelper[Count][];
            fCompoFxVolatilities      = new FXVolHelper[Count];

            for (int i = 0; i < Count; i++)
            {
                fComponentAssetFxRates.Add(factors.GetInterface<IFxRate>(fPrices[i].DomesticCurrency()));
                fComponentFxRates.Add(factors.GetInterface<IFxRate>(this[i].Currency));

                if (NeedVol(this[i]))
                {
                    fVols.Add(factors.Get<ReferenceVol>(this[i].Reference_Type));
                    fFxVolatilities[i] = this[i].Currency != payoffCcy ? FXVolHelper.Get(factors, this[i].Currency, payoffCcy) : null;
                }
                else
                {
                    fVols.Add(null);
                    fFxVolatilities[i] = null;
                }

                // FX averaging and its compo adjustment is handled outside of basket logic.
                if (!fFxAvg && this[i].Currency != fPrices[i].DomesticCurrency())
                {
                    fCompoFxVolatilities[i] = FXVolHelper.Get(factors, fPrices[i].DomesticCurrency(), this[i].Currency);
                }
                else
                {
                    fCompoFxVolatilities[i] = null;
                }

                // For energy deals, fFxFxCorrelations wasn't populated properly in base.GetFactors(...).
                for (int j = 0; j < i; j++)
                {
                    // Correlations between pairs of assets. Here we have to re-subscribe fCorrelations apart from what's done in base.GetFactors(...)
                    // because the condition (fPrices[i].DomesticCurrency() != fPrices[j].DomesticCurrency()) (i.e., the asset currencies are different)
                    // is handled differently for energy deals and commodity / equity / fx deals.
                    if (this[i].GetAssetID() != this[j].GetAssetID() || fPrices[i].DomesticCurrency() != fPrices[j].DomesticCurrency())
                    {
                        fCorrelations[i][j] = CorrelationHelper.Get(factors, fCorrelationSet, typeof(IReferencePrice), this[i].GetAssetID(), this[i].Currency,
                                                                             typeof(IReferencePrice), this[j].GetAssetID(), this[j].Currency);
                    }
                    else
                    {
                        fCorrelations[i][j] = null;
                    }

                    // Correlations between FX rates for pairs of compo basket components
                    // FX averaging and its compo adjustment is handled outside of basket logic.
                    if (!fFxAvg && this[j].Currency != this[i].Currency && this[i].Currency != fPrices[i].DomesticCurrency() && this[j].Currency != fPrices[j].DomesticCurrency())
                        fFxFxCorrelations[i][j] = CorrelationHelper.Get(factors, typeof(IFxRate), fPrices[i].DomesticCurrency(), this[i].Currency,
                                                                                 typeof(IFxRate), fPrices[j].DomesticCurrency(), this[j].Currency);

                    fCorrelations[j][i]     = fCorrelations[i][j];
                    fFxFxCorrelations[j][i] = fFxFxCorrelations[i][j];
                }

                // Correlations between asset prices and FX rates for compo asset/currency pairs
                fCompoAssetFxCorrelations[i] = new CorrelationHelper[Count];
                for (int j = 0; j < Count; ++j)
                {
                    if (this[j].Currency != fPrices[j].DomesticCurrency() && needCompoFxVol)
                    {
                        fCompoAssetFxCorrelations[i][j] = CorrelationHelper.Get(factors, typeof(IReferencePrice), this[i].GetAssetID(), this[i].Currency,
                                                                                    typeof(IFxRate), fPrices[j].DomesticCurrency(), this[j].Currency);
                    }
                }
            }

            Validate();
        }

        /// <summary>
        /// Gets the basket price.
        /// </summary>
        public VectorInter GetBasketPrice(double now, TDate sampleDate)
        {
            VectorInter v = VectorInter.Get(NumScenarios);
            GetBasketPrice(v.V, now, sampleDate);
            return v;
        }

        /// <summary>
        /// Gets the basket price.
        /// </summary>
        public void GetBasketPrice(Vector vout, double now, TDate sampleDate)
        {
            GetBasketPrice(vout, now, sampleDate, null);
        }

        /// <summary>
        /// Gets the basket price.
        /// </summary>
        public virtual void GetBasketPrice(Vector vout, double t, TDate sampleDate, Vector[] priceBreakdown)
        {
            vout.Clear();
            using (var cache = Vector.Cache(NumScenarios))
            {
                Vector weightedForwardPrice = cache.Get();
                for (int idx = 0; idx < Count; ++idx)
                {
                    GetWeightedComponentForwardPrice(weightedForwardPrice, t, idx, sampleDate);
                    vout.Add(weightedForwardPrice);
                }
            }
        }

        /// <summary>
        /// Volatility of basket price.
        /// </summary>
        public void GetBasketVolatility(Vector vout, double t, TDate sampleDate, double tSample, Vector[] priceBreakdown, double strike)
        {
            using (var cache = Vector.Cache(NumScenarios))
            {
                GetBasketVolatility(vout, t, sampleDate, tSample, priceBreakdown, cache.Get(strike));
            }
        }

        /// <summary>
        /// Volatility of basket price.
        /// </summary>
        public virtual void GetBasketVolatility(Vector vout, double t, TDate sampleDate, double tSample, Vector[] priceBreakdown, Vector strike)
        {
            if (Count == 0 || tSample <= t)
                return;

            if (fCurrSamplingPoint == null)
                fCurrSamplingPoint = new CurrSamplingPoint(this);

            fCurrSamplingPoint.fSampleDate = sampleDate;
            fCurrSamplingPoint.fSamplingTime = tSample;

            GetBasketPrice(fCurrSamplingPoint.fSamplingPtBasketPriceVec, t, sampleDate);

            Volatility(vout, t, strike, tSample);
        }

        /// <summary>
        /// Returns true if volatility of component is reqired for pricing.
        /// </summary>
        protected virtual bool NeedVol(EnergyBasketPricesComponent component)
        {
            return true;
        }

        /// <summary>
        /// Get the volatility of each component of the basket.
        /// </summary>
        protected override void GetVolatilities(Vector[] volatilities, double t, double tExpiry, Vector strike, Vector[] fxVolatilities, Vector[] componentExpiryVolatilities, Vector[] componentResetVolatilities, Vector[] fxExpiryVolatilities, Vector[] fxResetVolatilities, bool[] isCompo)
        {
            base.GetVolatilities(volatilities, t, tExpiry, strike, fxVolatilities, componentExpiryVolatilities, componentResetVolatilities, fxExpiryVolatilities, fxResetVolatilities, isCompo);

            // In energy deals, a basket component is compo if Currency of the component is different from the currency of its reference asset.
            // FX averaging and its compo adjustment is handled outside of basket logic.
            for (int i = 0; i < fComponentFxRates.Count; i++)
                isCompo[i] = !fFxAvg && (fComponentFxRates[i] != fComponentAssetFxRates[i]);
        }

        /// <summary>
        /// Covariance of component I and component J.
        /// </summary>
        /// <remarks>
        /// Handles the compo adjustments.
        /// </remarks>
        protected override void GetCovariance(Vector covariance, Vector volatilityI, Vector volatilityJ, Vector fxVolatilityI, Vector fxVolatilityJ, Vector componentExpiryVolatilityI, Vector componentExpiryVolatilityJ, Vector componentResetVolatilityI, Vector componentResetVolatilityJ, Vector fxExpiryVolatilityI, Vector fxExpiryVolatilityJ, Vector fxResetVolatilityI, Vector fxResetVolatilityJ, int firstAssetIndex, int secondAssetIndex, double t, double tExpiry, bool isCompoI, bool isCompoJ)
        {
            covariance.Assign(volatilityI * volatilityJ);

            if (fCorrelations[firstAssetIndex][secondAssetIndex] != null)
                covariance.MultiplyBy(fCorrelations[firstAssetIndex][secondAssetIndex].Get(t));

            if (isCompoJ)
                covariance.Add(fCompoAssetFxCorrelations[firstAssetIndex][secondAssetIndex].Get(t) * volatilityI * volatilityJ);

            if (isCompoI)
                covariance.Add(fCompoAssetFxCorrelations[secondAssetIndex][firstAssetIndex].Get(t) * volatilityJ * fxVolatilityI);

            if (isCompoI && isCompoJ)
            {
                if (this[firstAssetIndex].Currency == this[secondAssetIndex].Currency)
                    covariance.Add(fxVolatilityI * fxVolatilityJ);
                else
                    covariance.Add(fFxFxCorrelations[firstAssetIndex][secondAssetIndex].Get(t) * fxVolatilityI * fxVolatilityJ);
            }
        }

        /// <summary>
        /// Initialise forward price and fx volatilities of a component.
        /// </summary>
        protected override void InitialiseComponentForwardPricesFXVol(double t, double tExpiry, int assetIndex, Vector weightedForwardPrices, Vector fxVolatilities, Vector fxResetVolatilities, Vector fxExpiryVolatilities, ref bool isCompo)
        {
            GetWeightedComponentForwardPrice(weightedForwardPrices, assetIndex, t, tExpiry);

            // FX averaging and its compo adjustment is handled outside of basket logic.
            if (fFxVolatilities != null && fComponentFxRates[assetIndex] != fComponentAssetFxRates[assetIndex] && !fFxAvg)
            {
                isCompo = true;
                GetComponentFXVolatility(fxVolatilities, fxExpiryVolatilities, fxResetVolatilities, t, tExpiry, assetIndex);
            }
            else
            {
                fxVolatilities.Clear();
                fxExpiryVolatilities.Clear();
                fxResetVolatilities.Clear();
            }
        }

        /// <summary>
        /// Get FX Volatility of component.
        /// </summary>
        protected override void GetComponentFXVolatility(Vector fxTotalVol, Vector fxExpiryVol, Vector fxResetVol, double t, double tExpiry, int componentIndex)
        {
            fxTotalVol.Assign(fCompoFxVolatilities[componentIndex].Get(t, null, null, tExpiry));
        }

        /// <summary>
        /// Component forward price multiplied by weight.
        /// </summary>
        protected override void GetWeightedComponentForwardPrice(Vector vout, int componentIndex, double t, double tSampletime)
        {
            GetWeightedComponentForwardPrice(vout, t, componentIndex, fCurrSamplingPoint.fSampleDate);
        }

        /// <summary>
        /// Volatility of components of the basket with moneyness set to ratio of basket strike to basket spot price.
        /// </summary>
        protected override void GetWeightedAverageVolatilities(Vector[] volatilities, double t, double tExpiry, Vector[] expiryVolatilities, Vector[] resetVolatilities, Vector strike)
        {
            for (int assetIndex = 0; assetIndex < Count; ++assetIndex)
            {
                GetComponentVolatility(volatilities[assetIndex], expiryVolatilities[assetIndex], resetVolatilities[assetIndex], assetIndex, t, strike, tExpiry);
            }
        }

        /// <summary>
        /// Volatility of component.
        /// </summary>
        /// <remarks>Called with moneyness set to basket strike.</remarks>
        protected virtual void GetComponentVolatility(Vector vout, Vector componentVolatility, Vector resetVolatility, int componentIndex, double t, Vector moneyness, double tExpiry)
        {
            using (var cache = Vector.CacheLike(vout))
            {
                var priceBreakdown = new Vector[fPrices[componentIndex].ParentTreeLength(0)];
                for (int j = 0; j < priceBreakdown.Length; ++j)
                    priceBreakdown[j] = cache.Get();

                Vector strike = cache.Get();
                EnergyBasketReturnsHelperMethods.GetComponentVolatilityHelper(vout, strike, priceBreakdown, moneyness, fCurrSamplingPoint.fSamplingPtBasketPriceVec, fPrices[componentIndex], fVols[componentIndex], fCurrSamplingPoint.fSampleDate, fOffset, fCurrSamplingPoint.fSamplingTime, t);
            }
        }

        /// <summary>
        /// Returns the weighted, compo/quanto adjusted component forward price.
        /// </summary>
        protected virtual void GetWeightedComponentForwardPrice(Vector forwardPrice, double t, int componentIndex, double sampleDate)
        {
            GetComponentForwardPrice(forwardPrice, componentIndex, t, sampleDate);
            forwardPrice.MultiplyBy(this[componentIndex].Weight);
        }

        /// <summary>
        /// Get period to calculate volatility.
        /// </summary>
        protected override void GetPeriod(double t, double tSample, out double tau)
        {
            tau = tSample - t;
        }

        /// <summary>
        /// Returns the unweighted, compo/quanto adjusted component forward price.
        /// </summary>
        protected virtual void GetComponentForwardPrice(Vector forwardPrice, int componentIndex, double t, double sampleDate)
        {
            bool isQuanto               = this[componentIndex].Currency != fPayoffCcy.FactorCurrency();
            bool isCompo                = fPrices[componentIndex].DomesticCurrency() != this[componentIndex].Currency;
            bool requireCompoAdjustment = isCompo && !fFxAvg; // adjustment for compo with FX averging is handled outside of baskets mechanism.

            using (var cache = Vector.CacheLike(forwardPrice))
            {
                var priceBreakdown = new Vector[fPrices[componentIndex].ParentTreeLength(0)];
                for (int j = 0; j < priceBreakdown.Length; ++j)
                    priceBreakdown[j] = cache.Get();

                fPrices[componentIndex].GetValue(forwardPrice, t, sampleDate, fOffset, priceBreakdown);

                // Making necessary quanto / compo adjustments when appropriate.
                if (requireCompoAdjustment)
                    forwardPrice.MultiplyBy((fComponentAssetFxRates[componentIndex].Get(t) / fComponentFxRates[componentIndex].Get(t)) * fComponentAssetFxRates[componentIndex].ForwardFactor(t, CalcUtils.DaysToYears(sampleDate - fPrices[componentIndex].GetParent().BaseDate), fComponentFxRates[componentIndex]));

                if (isQuanto)
                    EnergyBasketReturnsHelperMethods.QuantoAdjustment(forwardPrice, priceBreakdown, fFxVolatilities[componentIndex], fVols[componentIndex], fPrices[componentIndex], fAssetFxCorrelations[componentIndex][componentIndex], t, sampleDate, fOffset, NumScenarios);
            }
        }

        /// <summary>
        /// Validates for unsupported cases of energy baskets.
        /// </summary>
        /// <remarks>
        /// For baskets with FX averaging feature, the currencies of all energy Forward Price, and currencies of basket components, must be the same.
        /// </remarks>
        private void Validate()
        {
            bool foundFxAveragingComponents    = false;
            bool foundNonFxAveragingComponents = false;

            for (int i = 0; i < Count; i++)
            {
                if (fPrices[i].DomesticCurrency() != this[i].Currency && fFxAvg)
                {
                    if (i > 0 && fPrices[i].DomesticCurrency() != fPrices[i - 1].DomesticCurrency())
                        throw new AnalyticsException("Price factor currencies of all components should be same in FX averaging case");

                    if (i > 0 && this[i].Currency != this[i - 1].Currency)
                        throw new AnalyticsException("Currencies of all components should be same in FX averaging case");

                    foundFxAveragingComponents = true;
                }
                else
                {
                    foundNonFxAveragingComponents = true;
                }

                if (foundNonFxAveragingComponents && foundFxAveragingComponents)
                    throw new AnalyticsException("Components that allow FX averaging cannot be combined with components that do not allow FX averaging");
            }
        }

        /// <summary>
        /// A class to store the current sampling date, time and the basket price vector at that sample date for use
        /// in other energy basket pricer methods.
        /// </summary>
        protected class CurrSamplingPoint
        {
            public TDate fSampleDate;
            public double fSamplingTime;
            public Vector fSamplingPtBasketPriceVec = null;

            /// <summary>
            /// Initializes a new instance of the CurrSamplingPoint class.
            /// </summary>
            public CurrSamplingPoint(EnergyBasketPricesPricer<TEnergyBasketComponent> parent)
            {
                fSamplingPtBasketPriceVec = Vector.Create(parent.NumScenarios);
            }
        }
    }

    /// <summary>
    /// Basket pricer for energy option variants.
    /// </summary>
    [Serializable]
    public class EnergyBasketReturnsPricer : EnergyBasketPricesPricer<EnergyBasketPricesAndReturnsComponent>
    {
        protected Vector[] fAdjustedWeights = null;
        protected double fResetTime = 0.0;
        protected double fResetDate = 0.0;
        protected double fBasketMultiplier = 1.0;
        protected bool fIsResetPriceSet = false;

        /// <summary>
        /// Initializes a new instance of the EnergyBasketReturnsPricer class.
        /// </summary>
        public EnergyBasketReturnsPricer(EnergyBasketPricesAndReturns other, double baseDate, int offset, bool fxAvg)
            : base(other, offset, fxAvg)
        {
            fResetTime              = CalcUtils.DaysToYears(other.Reset_Date - baseDate);
            fResetDate          = other.Reset_Date;
            fAdjustedWeights    = new Vector[other.GetBasketComponentsList().Count];
            fBasketMultiplier   = other.Basket_Multiplier;
        }

        /// <summary>
        /// Cache all the factors associated with the basket. This should be called in PreValue().
        /// </summary>
        public override void GetFactors(PriceFactorList factors, string payoffCcy, bool needCompoFxVol, bool needQuantoFxVol)
        {
            base.GetFactors(factors, payoffCcy, needCompoFxVol, needQuantoFxVol);
            QuantoCompoBasketReturnsHelperMethods.InitializeBasketOfReturnWeights(ref fIsResetPriceSet, fAdjustedWeights,
                fResetTime, fBasketMultiplier, this, fFxRates, fPayoffCcy);
        }

        /// <summary>
        /// Gets the basket price.
        /// </summary>
        public override void GetBasketPrice(Vector vout, double t, TDate sampleDate, Vector[] priceBreakdown)
        {
            BasketReturnsHelperMethods.SetResetDateAssetOrReferencePrices(ref fIsResetPriceSet, fAdjustedWeights, this,
                fBasketMultiplier, t, fResetTime);
            base.GetBasketPrice(vout, t, sampleDate, priceBreakdown);
        }

        /// <summary>
        /// Volatility of basket price.
        /// </summary>
        public override void GetBasketVolatility(Vector vout, double t, TDate sampleDate, double tSample, Vector[] priceBreakdown, Vector strike)
        {
            if (tSample == fResetTime)
                return;
            base.GetBasketVolatility(vout, t, sampleDate, tSample, priceBreakdown, strike);
        }

        /// <summary>
        /// Returns the default value for the reset date spot price for basket of returns deals.
        /// </summary>
        public override void GetDefaultResetPrice(Vector resetSpotPrice, int componentIndex)
        {
            GetComponentForwardPrice(resetSpotPrice, componentIndex, 0.0, fPrices[componentIndex].GetParent().BaseDate);
        }

        /// <summary>
        /// Gets the reset date spot price for basket of returns deals.
        /// </summary>
        public override void GetResetPrice(Vector resetPrice, int componentIndex)
        {
            resetPrice.Clear();
            GetComponentForwardPrice(resetPrice, componentIndex, fResetTime, fResetDate);
        }

        /// <summary>
        /// Volatility of component.
        /// </summary>
        /// <remarks>Called with moneyness set to basket strike.</remarks>
        protected override void GetComponentVolatility(Vector vout, Vector componentVolatility, Vector resetVolatility, int componentIndex, double t, Vector moneyness, double tExpiry)
        {
            EnergyBasketReturnsHelperMethods.GetBasketReturnComponentVolatility(vout, componentVolatility, resetVolatility,
                moneyness, fCurrSamplingPoint.fSamplingPtBasketPriceVec, fPrices[componentIndex], fVols[componentIndex],
                fResetDate, fCurrSamplingPoint.fSampleDate, fOffset, t, fResetTime, fCurrSamplingPoint.fSamplingTime,
                fIsResetPriceSet);
        }

        /// <summary>
        /// Returns the weighted, compo/quanto adjusted component forward price.
        /// </summary>
        protected override void GetWeightedComponentForwardPrice(Vector forwardPrice, double t, int componentIndex, double sampleDate)
        {
            GetComponentForwardPrice(forwardPrice, componentIndex, t, sampleDate);
            forwardPrice.MultiplyBy(fAdjustedWeights[componentIndex]);
        }

        /// <summary>
        /// Get FX Volatility of component.
        /// </summary>
        /// <param name="fxSampleVol">Input as null vector. If basket of returns future case, returns fx vol at sample date.</param>
        /// <param name="fxResetVol">Input as null vector. If basket of returns future case, returns fx vol at reset date.</param>
        protected override void GetComponentFXVolatility(Vector fxTotalVol, Vector fxSampleVol, Vector fxResetVol, double t, double tSampleTime, int componentIndex)
        {
            if (fIsResetPriceSet)
                base.GetComponentFXVolatility(fxTotalVol, fxSampleVol, fxResetVol, t, tSampleTime, componentIndex);
            else
                BasketReturnsHelperMethods.GetComponentFutureFXVolatility(fxTotalVol, fxSampleVol, fxResetVol, fCompoFxVolatilities[componentIndex], fResetTime, tSampleTime, t);
        }

        /// <summary>
        /// Get period to calculate volatility.
        /// </summary>
        protected override void GetPeriod(double t, double tSample, out double tau)
        {
            if (fIsResetPriceSet)
                base.GetPeriod(t, tSample, out tau);
            else
                tau = tSample - fResetTime;
        }

        /// <summary>
        /// Covariance of component I and component J.
        /// </summary>
        protected override void GetCovariance(Vector covariance, Vector volatilityI, Vector volatilityJ, Vector fxVolatilityI, Vector fxVolatilityJ, Vector assetExpiryVolatilityI, Vector assetExpiryVolatilityJ, Vector assetResetVolatilityI, Vector assetResetVolatilityJ, Vector fxExpiryVolatilityI, Vector fxExpiryVolatilityJ, Vector fxResetVolatilityI, Vector fxResetVolatilityJ, int firstAssetIndex, int secondAssetIndex, double t, double tExpiry, bool isCompoI, bool isCompoJ)
        {
            if (fIsResetPriceSet || firstAssetIndex == secondAssetIndex)
                base.GetCovariance(covariance, volatilityI, volatilityJ, fxVolatilityI, fxVolatilityJ, assetExpiryVolatilityI, assetExpiryVolatilityJ, assetResetVolatilityI, assetResetVolatilityJ, fxExpiryVolatilityI, fxExpiryVolatilityJ, fxResetVolatilityI, fxResetVolatilityJ, firstAssetIndex, secondAssetIndex, t, tExpiry, isCompoI, isCompoJ);
            else
                QuantoCompoBasketReturnsHelperMethods.GetCovarianceForBasketReturnsFutureCase(covariance, assetExpiryVolatilityI, assetExpiryVolatilityJ, assetResetVolatilityI, assetResetVolatilityJ, fxExpiryVolatilityI, fxExpiryVolatilityJ, fxResetVolatilityI, fxResetVolatilityJ, firstAssetIndex, secondAssetIndex, t, tExpiry, fResetTime, isCompoI, isCompoJ, fCorrelations, fCompoAssetFxCorrelations, fFxFxCorrelations, this);
        }

        /// <summary>
        /// Returns the unweighted, compo/quanto adjusted component forward price.
        /// </summary>
        protected override void GetComponentForwardPrice(Vector forwardPrice, int componentIndex, double t, double sampleDate)
        {
            base.GetComponentForwardPrice(forwardPrice, componentIndex, t, sampleDate);
            if (!fIsResetPriceSet && fResetTime > 0.0 && t < fResetTime)
            {
                // If initialising or setting weights, !fIsResetPricesSet == true
                EnergyBasketReturnsHelperMethods.GetFutureCaseComponentForwardPrice(forwardPrice, fPrices[componentIndex],
                    fFxVolatilities[componentIndex], fVols[componentIndex], fComponentAssetFxRates[componentIndex], fComponentFxRates[componentIndex], fPayoffCcy,
                    fAssetFxCorrelations[componentIndex][componentIndex], fOffset, fResetDate,
                    fResetTime, t, fFxAvg, NumScenarios);
            }
        }
    }

    /// <summary>
    /// Basket pricer for energy swap basket.
    /// </summary>
    /// <typeparam name="TEnergyBasketComponent">The type of the energy basket component.</typeparam>
    [Serializable]
    public class EnergyCashflowBasketPricesPricer<TEnergyBasketComponent> : EnergyBasketPricesPricer<TEnergyBasketComponent>
        where TEnergyBasketComponent : EnergyBasketPricesComponent, new()
    {
        /// <summary>
        /// Initializes a new instance of the EnergyCashflowBasketPricesPricer class.
        /// </summary>
        public EnergyCashflowBasketPricesPricer(BasketQuantoCompoComponents<TEnergyBasketComponent> other, int offset, bool fxAvg)
            : base(other, offset, fxAvg)
        {
        }

        /// <summary>
        /// Returns true only if component is a Quanto type.
        /// </summary>
        /// <remarks>
        /// Swap basket components need volatility only to perform quanto adjustment of quanto components.
        /// </remarks>
        protected override bool NeedVol(EnergyBasketPricesComponent component)
        {
            return fPayoffCcy.FactorCurrency() != component.Currency;
        }
    }

    /// <summary>
    /// Basket pricer for energy swap basket.
    /// </summary>
    [Serializable]
    public class EnergyCashflowBasketReturnsPricer : EnergyBasketReturnsPricer
    {
        /// <summary>
        /// Initializes a new instance of the EnergyCashflowBasketReturnsPricer class.
        /// </summary>
        public EnergyCashflowBasketReturnsPricer(EnergyBasketPricesAndReturns other, double baseDate, int offset, bool fxAvg)
            : base(other, baseDate, offset, fxAvg)
        {
        }

        /// <summary>
        /// Returns true only if component is a Quanto type.
        /// </summary>
        /// <remarks>
        /// Swap basket quanto components need volatility to perform quanto adjustment.
        /// </remarks>
        protected override bool NeedVol(EnergyBasketPricesComponent component)
        {
            return fPayoffCcy.FactorCurrency() != component.Currency;
        }
    }

    /// <summary>
    /// Specialization of basket pricer.
    /// </summary>
    /// <typeparam name="TEquityBasketComponent">The type of the equity basket component.</typeparam>
    [Serializable]
    public class EquityBasketPricesPricer<TEquityBasketComponent> : AssetBasketPricer<IEquityPrice, TEquityBasketComponent, IEquityPriceVol>
        where TEquityBasketComponent : EquityBasketPricesComponent, new()
    {
        private int fCurrentComponentIndex; // only required for QuantoAdjustForwardFactor, which is used for calculating dividends.

        /// <summary>
        /// Initializes a new instance of the EquityBasketPricesPricer class.
        /// </summary>
        public EquityBasketPricesPricer(BasketQuantoCompoComponents<TEquityBasketComponent> other)
            : base(other)
        {
        }

        /// <summary>
        /// Gets the accrued basket dividends.
        /// </summary>
        /// <remarks>
        /// Currently only supported for equity basket of prices.
        /// In calculating accrued dividends, this method assumes continuous reinvestment of each basket component's accrued dividends at that basket component's forecast rate. If tPay > t, this method returns the undiscounted value of the dividends (which accrued between tAccrualStart and t) at tPay. The undiscounted value of the accrued dividends assumes reinvestment of each basket component's dividends at that basket component's forecast rate from t to tPay.
        /// </remarks>
        public virtual void GetAccruedBasketDividends(double tAccrualStart, double t, double tPay, double knownRealizedDividends, Vector accruedBasketDividends)
        {
            accruedBasketDividends.Clear();

            using (var cache = Vector.Cache(NumScenarios))
            {
                Vector accruedComponentDividends = cache.Get();

                for (fCurrentComponentIndex = 0; fCurrentComponentIndex < Count; ++fCurrentComponentIndex)
                {
                    fPrices[fCurrentComponentIndex].GetAccruedDividends(QuantoAdjustForwardFactor, tAccrualStart, t, tPay, 0.0, this[fCurrentComponentIndex].Payoff_Type, (EquityPriceVol)fVols[fCurrentComponentIndex], fFxRates[fCurrentComponentIndex], accruedComponentDividends);
                    accruedBasketDividends.Add(accruedComponentDividends * this[fCurrentComponentIndex].Units);
                }

                Vector reinvestedKnownDividends = cache.Get();
                GetReinvestedKnownDividendValue(knownRealizedDividends, tAccrualStart, t, tPay, reinvestedKnownDividends);
                accruedBasketDividends.Add(reinvestedKnownDividends);
            }
        }

        /// <summary>
        /// Gets the equivalent basket repo (or forward projection) factor between time tStart and tEnd at valuation time t.
        /// </summary>
        /// <remarks>
        /// In the single asset case, the asset repo (or forward project) rate is the rate used to project the forward value of the asset + dividends.
        /// The basket repo (or forward projection) rate is therefore rate we use to project the forward value of the basket + basket dividends.
        /// Noting in general t is less than tStart, in the single case, Forward value of asset + dividends accrued between tStart and tEnd  = F_asset(t,tStart) / D_repo(tStart, tEnd).
        /// In the basket case, we must therefore define D_basketRepo via the equation: Forward value of basket + basket dividends accrued between tStart and tEnd = F_basket(t,tStart) / D_basketRepo(tStart,tEnd).
        /// But Forward value of basket + basket dividends between tStart and tEnd = \sum_i componentWeight_i * (forward value of asset_i + dividends_i between tStart and tEnd).
        /// Therefore, D_basketRepo(tStart, tEnd) = F_basket(t,tStart) / [\sum_i componentWeight_i * (Forward value of asset_i + dividends_i between tStart and tEnd)]
        /// </remarks>
        public void GetBasketRepoDiscountFactor(Vector basketRepoRate, double t, double tStart, double tEnd)
        {
            basketRepoRate.Clear();

            using (var cache = Vector.Cache(NumScenarios))
            {
                Vector weightedAssetForwardPrice = cache.Get();

                if (t >= tStart)
                {
                    for (int i = 0; i < Count; ++i)
                    {
                        GetWeightedComponentSpotPrice(weightedAssetForwardPrice, i, tStart);
                        basketRepoRate.Add(weightedAssetForwardPrice / fPrices[i].DomesticRate(fFxRates[i]).Get(tStart, tEnd));
                    }
                }
                else
                {
                    for (int i = 0; i < Count; ++i)
                    {
                        GetWeightedComponentForwardPrice(weightedAssetForwardPrice, i, t, tStart);
                        basketRepoRate.Add(weightedAssetForwardPrice * fPrices[i].DomesticRate(fFxRates[i]).Get(t, tStart) / fPrices[i].DomesticRate(fFxRates[i]).Get(t, tEnd));
                    }
                }
            }

            basketRepoRate.Assign(ForwardPrice(t, tStart) / (fPayoffCcy.Get(t) * basketRepoRate));
        }

        /// <summary>
        /// Gets the equivalent basket repo (or forward projection) factor between time tStart and tEnd at valuation time t.
        /// </summary>
        /// <remarks>
        /// In the single asset case, the asset repo (or forward project) rate is the rate used to project the forward value of the asset + dividends.
        /// The basket repo (or forward projection) rate is therefore rate we use to project the forward value of the basket + basket dividends.
        /// Noting in general t is less than tStart, in the single case, Forward value of asset + dividends accrued between tStart and tEnd  = F_asset(t,tStart) / D_repo(tStart, tEnd).
        /// In the basket case, we must therefore define D_basketRepo via the equation: Forward value of basket + basket dividends accrued between tStart and tEnd = F_basket(t,tStart) / D_basketRepo(tStart,tEnd).
        /// But Forward value of basket + basket dividends between tStart and tEnd = \sum_i componentWeight_i * (forward value of asset_i + dividends_i between tStart and tEnd).
        /// Therefore, D_basketRepo(tStart, tEnd) = F_basket(t,tStart) / [\sum_i componentWeight_i * (Forward value of asset_i + dividends_i between tStart and tEnd)]
        /// </remarks>
        public VectorInter GetBasketRepoDiscountFactor(double t, double tStart, double tEnd)
        {
            VectorInter v = VectorInter.Get(NumScenarios);
            GetBasketRepoDiscountFactor(v.V, t, tStart, tEnd);
            return v;
        }

        /// <summary>
        /// Adds Component information to Intra-valuation diagnostics
        /// </summary>
        protected override void DoAddIntraValuationDiagnostics(IIntraValuationDiagnosticsWriter writer, double valueTime, double timeToForward, VectorScopedCache.Scope cache)
        {
            if (writer.Level == IntraValuationDiagnosticsLevel.None)
                return;

            // fCorrelations & fAssetFxCorrelation
            using (IntraValuationDiagnosticsHelper.StartBasketCorrelations(writer))
            {
                HashSet<string> assetPairs = new HashSet<string>();
                for (int i = 0; i < Count; i++)
                {
                    for (int j = 0; j < Count; j++)
                    {
                        string asset1 = this[i].GetAssetID();
                        string asset2 = this[j].GetAssetID();
                        string currency = this[j].Currency;

                        if (fCorrelations[i][j] != null && i < j && assetPairs.Add(asset1 + asset2) && assetPairs.Add(asset2 + asset1))
                            IntraValuationDiagnosticsHelper.AddCorrelation(writer, this[i].GetAssetID(), this[j].GetAssetID(), fCorrelations[i][j].Value);

                        if (fAssetFxCorrelations[i][j] != null && assetPairs.Add(asset1 + currency))
                            IntraValuationDiagnosticsHelper.AddCorrelation(writer, this[i].GetAssetID(), this[j].Currency, fAssetFxCorrelations[i][j].Value);
                    }
                }
            }
        }

        /// <summary>
        /// Quanto adjust forward factor for quanto dividend calculations.
        /// </summary>
        /// <remarks>This method is used as a delegate in GetAccruedBasketDividends().</remarks>
        protected void QuantoAdjustForwardFactor(Vector forwardFactor, double t, double tSettle, ISpotProcessVol assetPriceVol)
        {
            forwardFactor.MultiplyBy(VectorMath.Exp((t - tSettle) * fAssetFxCorrelations[fCurrentComponentIndex][fCurrentComponentIndex].Get(t) * fFxVolatilities[fCurrentComponentIndex].Get(t, null, null, tSettle) * fVols[fCurrentComponentIndex].Get(t, null, null, tSettle)));
        }

        /// <summary>
        /// Gets the reinvested known dividend value.
        /// </summary>
        /// <remarks>
        /// Reinvestment rate used is the basket repo rate. Ideally, we would know the known dividend amount from each basket component and use that basket component's repo rate to estimate the value of the reinvested dividends from that basket component summed over all basket components. However, as we do not know the breakdown, we must use the basket repo rate, which is defined in the method GetBasketRepoDiscountFactor. This has the effect of assuming the dividends are reinvested across the basket as a whole in accordance with the basket weights.
        /// </remarks>
        private void GetReinvestedKnownDividendValue(double knownRealizedDividends, double tAccrualStart, double t, double tPay, Vector reinvestedKnownDividends)
        {
            reinvestedKnownDividends.Assign(knownRealizedDividends);
            using (var cache = Vector.Cache(NumScenarios))
            {
                Vector dfTimeStep = cache.Get();

                if (tAccrualStart == t)
                    return;

                double months = CalcUtils.YearsToMonths(t - tAccrualStart);
                int iterations = Math.Max(10, (int)months); // iterate over each month or, if lower, 10 iterations.
                double dt = (t - tAccrualStart) / iterations;

                double time = tAccrualStart;

                for (int i = 0; i < iterations; i++, time += dt)
                {
                    dfTimeStep.Assign(GetBasketRepoDiscountFactor(time, time, time + dt));
                    reinvestedKnownDividends.Assign(reinvestedKnownDividends / dfTimeStep);
                }

                // reinvest accrued dividends in mma until tPay.
                if (tPay > t)
                    reinvestedKnownDividends.MultiplyBy(1.0 / GetBasketRepoDiscountFactor(t, t, tPay));
            }
        }
    }

    /// <summary>
    /// Specialization of basket pricer.
    /// </summary>
    /// <typeparam name="TEquityBasketComponent">The type of the equity basket component.</typeparam>
    [Serializable]
    public class EquityBasketPricesForwardPricer<TEquityBasketComponent> : EquityBasketPricesPricer<TEquityBasketComponent>
        where TEquityBasketComponent : EquityBasketPricesComponent, new()
    {
        /// <summary>
        /// Initializes a new instance of the EquityBasketPricesForwardPricer class.
        /// </summary>
        public EquityBasketPricesForwardPricer(BasketQuantoCompoComponents<TEquityBasketComponent> other)
            : base(other)
        {
        }

        /// <summary>
        /// Returns true only if component is a Quanto type.
        /// </summary>
        /// <remarks>
        /// Forward and swap basket components need volatility only to perform quanto adjustment of quanto components.
        /// </remarks>
        protected override bool NeedVol(TEquityBasketComponent component)
        {
            return fPayoffCcy.FactorCurrency() != component.Currency && component.Payoff_Type == PayoffType.Quanto;
        }
    }

    /// <summary>
    /// Specialization of basket pricer.
    /// </summary>
    /// <typeparam name="TEquityBasketComponent">The type of the equity basket component.</typeparam>
    [Serializable]
    public class EquityBasketPricesSpotPricer<TEquityBasketComponent> : EquityBasketPricesPricer<TEquityBasketComponent>
        where TEquityBasketComponent : EquityBasketPricesComponent, new()
    {
        /// <summary>
        /// Initializes a new instance of the EquityBasketPricesForwardPricer class.
        /// </summary>
        public EquityBasketPricesSpotPricer(BasketQuantoCompoComponents<TEquityBasketComponent> other)
            : base(other)
        {
        }

        /// <summary>
        /// Returns whether the basket component's asset volatility is needed to price the basket
        /// </summary>
        /// <remarks>
        ///  Returns false. Spot deals don't need vol even if quanto as no forward factor required.
        /// </remarks>
        protected override bool NeedVol(TEquityBasketComponent component)
        {
            return false;
        }
    }

    /// <summary>
    /// Specialization of basket pricer.
    /// </summary>
    [Serializable]
    public class EquityBasketReturnsPricer : EquityBasketPricesPricer<EquityBasketPricesAndReturnsComponent>
    {
        protected Vector[] fAdjustedWeights = null;
        protected double fResetTime = 0.0;
        protected double fBasketMultiplier = 1.0;
        protected bool fIsResetPriceSet = false;

        /// <summary>
        /// Initializes a new instance of the EquityBasketReturnsPricer class.
        /// </summary>
        public EquityBasketReturnsPricer(EquityBasketPricesAndReturns other, double baseDate)
            : base(other)
        {
            fResetTime              = CalcUtils.DaysToYears(other.Reset_Date - baseDate);
            fAdjustedWeights    = new Vector[other.GetBasketComponentsList().Count];
            fBasketMultiplier   = other.Basket_Multiplier;
        }

        /// <summary>
        /// Basket spot price at time t.
        /// </summary>
        public override void SpotPrice(Vector spotPrice, double t)
        {
            AssetFxBasketReturnsHelperMethods.SpotPrice<EquityBasketPricesAndReturnsComponent, IEquityPrice>(spotPrice, ref fIsResetPriceSet, fAdjustedWeights, this, fPrices, fFxRates, fPayoffCcy, fBasketMultiplier, t, fResetTime);
        }

        /// <summary>
        /// Basket forward price divided by basket spot price.
        /// </summary>
        public override void ForwardFactor(Vector forwardFactor, double t, double u)
        {
            AssetFxBasketReturnsHelperMethods.ForwardFactor<EquityBasketPricesAndReturnsComponent, IEquityPrice>(forwardFactor, ref fIsResetPriceSet, fAdjustedWeights, fPrices, this, fAssetFxCorrelations, fVols, fFxVolatilities, fFxRates, fPayoffCcy, fBasketMultiplier, t, u, fResetTime);
        }

        /// <summary>
        /// Get volatility of basket price.
        /// </summary>
        public override VectorInter GetBasketVolatility(double t, Vector spot, Vector strike, double tExpiry)
        {
            return AssetFxBasketReturnsHelperMethods.GetBasketVolatility<EquityBasketPricesAndReturnsComponent, IEquityPrice>(ref fIsResetPriceSet, fAdjustedWeights, strike, this, fBasketMultiplier, t, fResetTime, tExpiry);
        }

        /// <summary>
        /// Returns the default value for the reset date spot price for basket of returns deals.
        /// </summary>
        public override void GetDefaultResetPrice(Vector resetSpotPrice, int componentIndex)
        {
            AssetBasketReturnsHelperMethods.SetDefaultResetAssetPrice<EquityBasketPricesAndReturnsComponent>(resetSpotPrice, fPrices[componentIndex], this[componentIndex], fPayoffCcy, fFxRates[componentIndex]);
        }

        /// <summary>
        /// Gets the reset date spot price for basket of returns deals.
        /// </summary>
        public override void GetResetPrice(Vector resetPrice, int index)
        {
            AssetFxBasketReturnsHelperMethods.GetResetPrice(resetPrice, fPrices[index], fPayoffCcy, fFxRates[index], fResetTime, this[index].IsCompo());
        }

        /// <summary>
        /// Gets the accrued basket dividends.
        /// </summary>
        /// <remarks>Only implemented for baskets of prices.</remarks>
        public override void GetAccruedBasketDividends(double tAccrualStart, double t, double tPay, double knownRealizedDividends, Vector accruedDividends)
        {
            throw new NotImplementedException();
        }

        /// <summary>
        /// Cache all the factors associated with the basket. This should be called in PreValue().
        /// </summary>
        public override void GetFactors(PriceFactorList factors, string payoffCcy, bool needCompoFxVol, bool needQuantoFxVol)
        {
            base.GetFactors(factors, payoffCcy, needCompoFxVol, needQuantoFxVol);
            QuantoCompoBasketReturnsHelperMethods.InitializeBasketOfReturnWeights(ref fIsResetPriceSet, fAdjustedWeights,
                fResetTime, fBasketMultiplier, this, fFxRates, fPayoffCcy);
        }

        /// <summary>
        /// Component forward price divided by component spot price.
        /// </summary>
        protected override void GetComponentForwardFactor(Vector forwardFactor, int componentIndex, double t, double tExpiry)
        {
            AssetFxBasketReturnsHelperMethods.GetComponentForwardFactor(forwardFactor, fPrices[componentIndex], fAssetFxCorrelations[componentIndex][componentIndex], fFxRates[componentIndex], fPayoffCcy, fFxVolatilities[componentIndex], fVols[componentIndex], t, fResetTime, tExpiry, this[componentIndex].IsCompo(), fIsResetPriceSet);
        }

        /// <summary>
        /// Component forward price multiplied by weight.
        /// </summary>
        protected override void GetWeightedComponentForwardPrice(Vector vout, int index, double t, double tExpiry)
        {
            AssetFxBasketReturnsHelperMethods.GetWeightedComponentForwardPrice(vout, fAdjustedWeights[index], fPrices[index], fAssetFxCorrelations[index][index], fFxRates[index], fPayoffCcy, fFxVolatilities[index], fVols[index], t, fResetTime, tExpiry, this[index].IsCompo(), fIsResetPriceSet);
        }

        /// <summary>
        /// Get FX Volatility of component.
        /// </summary>
        /// <param name="fxExpiryVol">Input as null vector. If basket of returns future case, returns fx vol at sample date.</param>
        /// <param name="fxResetVol">Input as null vector. If basket of returns future case, returns fx vol at reset date.</param>
        protected override void GetComponentFXVolatility(Vector fxTotalVol, Vector fxExpiryVol, Vector fxResetVol, double t, double tExpiry, int componentIndex)
        {
            if (fIsResetPriceSet)
                base.GetComponentFXVolatility(fxTotalVol, fxExpiryVol, fxResetVol, t, tExpiry, componentIndex);
            else
                BasketReturnsHelperMethods.GetComponentFutureFXVolatility(fxTotalVol, fxExpiryVol, fxResetVol, fFxVolatilities[componentIndex], fResetTime, tExpiry, t);
        }

        /// <summary>
        /// Volatility of component.
        /// </summary>
        /// <param name="expiryVolatility">Null vector that needs to be assigned to component volatility at tExpiry for future case basket of returns.</param>
        /// <param name="resetVolatility">Null vector that needs to be assigned to component volatility at tReset for future case basket of returns.</param>
        /// <remarks>Called with moneyness set to ratio of basket strike to basket spot price.</remarks>
        protected override void GetComponentVolatility(Vector vout, Vector expiryVolatility, Vector resetVolatility, int index, double t, Vector spot, Vector strike, double tExpiry)
        {
            AssetFxBasketReturnsHelperMethods.GetComponentVolatility(vout, expiryVolatility, resetVolatility, spot, strike, fVols[index], t, fResetTime, tExpiry, fIsResetPriceSet);
        }

        /// <summary>
        /// Adjusted weight of component. 
        /// </summary>
        protected override void GetComponentWeight(Vector componentSingleBasketWeight, int assetIndex)
        {
            componentSingleBasketWeight.Assign(fAdjustedWeights[assetIndex]);
        }

        /// <summary>
        /// Covariance of component I and component J.
        /// </summary>
        protected override void GetCovariance(Vector covariance, Vector volatilityI, Vector volatilityJ, Vector fxVolatilityI, Vector fxVolatilityJ, Vector assetExpiryVolatilityI, Vector assetExpiryVolatilityJ, Vector assetResetVolatilityI, Vector assetResetVolatilityJ, Vector fxExpiryVolatilityI, Vector fxExpiryVolatilityJ, Vector fxResetVolatilityI, Vector fxResetVolatilityJ, int firstAssetIndex, int secondAssetIndex, double t, double tExpiry, bool isCompoI, bool isCompoJ)
        {
            if (fIsResetPriceSet || firstAssetIndex == secondAssetIndex)
                base.GetCovariance(covariance, volatilityI, volatilityJ, fxVolatilityI, fxVolatilityJ, assetExpiryVolatilityI, assetExpiryVolatilityJ, assetResetVolatilityI, assetResetVolatilityJ, fxExpiryVolatilityI, fxExpiryVolatilityJ, fxResetVolatilityI, fxResetVolatilityJ, firstAssetIndex, secondAssetIndex, t, tExpiry, isCompoI, isCompoJ);
            else
                QuantoCompoBasketReturnsHelperMethods.GetCovarianceForBasketReturnsFutureCase(covariance, assetExpiryVolatilityI, assetExpiryVolatilityJ, assetResetVolatilityI, assetResetVolatilityJ, fxExpiryVolatilityI, fxExpiryVolatilityJ, fxResetVolatilityI, fxResetVolatilityJ, firstAssetIndex, secondAssetIndex, t, tExpiry, fResetTime, isCompoI, isCompoJ, fCorrelations, fAssetFxCorrelations, fFxFxCorrelations, this);
        }

        /// <summary>
        /// Component spot price or gross return at time t multiplied by units.
        /// </summary>
        protected override void GetWeightedComponentSpotPrice(Vector spotPrice, int componentIndex, double t)
        {
            AssetFxBasketReturnsHelperMethods.GetWeightedComponentSpotPrice(spotPrice, fAdjustedWeights[componentIndex], fPrices[componentIndex], fPayoffCcy, fFxRates[componentIndex], fIsResetPriceSet, this[componentIndex].IsCompo(), t);
        }

        /// <summary>
        /// Get period to calculate volatility.
        /// </summary>
        protected override void GetPeriod(double t, double tExpiry, out double tau)
        {
            if (fIsResetPriceSet)
                base.GetPeriod(t, tExpiry, out tau);
            else
                tau = tExpiry - fResetTime;
        }
    }

    /// <summary>
    /// Specialization of basket pricer.
    /// </summary>
    /// <typeparam name="TFxBasketComponent">The type of the FX basket component.</typeparam>
    [Serializable]
    public class FXBasketPricesPricer<TFxBasketComponent> : AssetFXBasketPricer<IFxRate, TFxBasketComponent>
        where TFxBasketComponent : FXBasketPricesComponent, new()
    {
        /// <summary>
        /// Initializes a new instance of the FXBasketPricesPricer class.
        /// </summary>
        public FXBasketPricesPricer(Basket<TFxBasketComponent> other)
            : base(other)
        {
        }

        /// <summary>
        /// Cache all the factors associated with the basket. This should be called in PreValue().
        /// </summary>
        public override void GetFactors(PriceFactorList factors, string payoffCcy, bool needCompoFxVol, bool needQuantoFxVol)
        {
            base.GetFactors(factors, payoffCcy, needCompoFxVol, needQuantoFxVol);

            for (int i = 0; i < Count; i++)
            {
                fVols.Add(FXVolHelper.Get(factors, this[i].Asset, this[i].Currency));
                fFxVolatilities[i] = this[i].Currency != payoffCcy ? FXVolHelper.Get(factors, this[i].Currency, payoffCcy) : null;
            }
        }

        /// <summary>
        /// Adds Component information to Intra-valuation diagnostics
        /// </summary>
        protected override void DoAddIntraValuationDiagnostics(IIntraValuationDiagnosticsWriter writer, double valueTime, double timeToForward, VectorScopedCache.Scope cache)
        {
            Vector compFactor = cache.GetClear();

            for (int compIndex = 0; compIndex < Count; compIndex++)
            {
                if (fPrices[compIndex].FactorRate() != null)
                {
                    fPrices[compIndex].FactorRate().GetValue(compFactor, valueTime, timeToForward);
                    IntraValuationDiagnosticsHelper.AddCurrencyProperties(writer, compFactor, fPrices[compIndex].FactorCurrency(), valueTime, timeToForward);
                }
            }
        }
    }

    /// <summary>
    /// Specialization of basket pricer.
    /// </summary>
    [Serializable]
    public class FxBasketReturnsPricer : FXBasketPricesPricer<FXBasketPricesAndReturnsComponent>
    {
        protected Vector[] fAdjustedWeights = null;
        protected double fResetTime = 0.0;
        protected double fBasketMultiplier = 1.0; // Use only inside the pricer, it is not displayed to the user
        protected bool fIsResetPriceSet = false;

        /// <summary>
        /// Initializes a new instance of the FxBasketReturnsPricer class.
        /// </summary>
        public FxBasketReturnsPricer(FXBasketPricesAndReturns other, double baseDate)
            : base(other)
        {
            fResetTime = CalcUtils.DaysToYears(other.Reset_Date - baseDate);
            fAdjustedWeights = new Vector[other.GetBasketComponentsList().Count];
            fBasketMultiplier = other.Basket_Multiplier;
        }

        /// <summary>
        /// Basket spot price at time t.
        /// </summary>
        public override void SpotPrice(Vector spotPrice, double t)
        {
            AssetFxBasketReturnsHelperMethods.SpotPrice<FXBasketPricesAndReturnsComponent, IFxRate>(spotPrice, ref fIsResetPriceSet, fAdjustedWeights, this, fPrices, fFxRates, fPayoffCcy, fBasketMultiplier, t, fResetTime);
        }

        /// <summary>
        /// Basket forward price divided by basket spot price.
        /// </summary>
        public override void ForwardFactor(Vector forwardFactor, double t, double u)
        {
            AssetFxBasketReturnsHelperMethods.ForwardFactor<FXBasketPricesAndReturnsComponent, IFxRate>(forwardFactor, ref fIsResetPriceSet, fAdjustedWeights, fPrices, this, fAssetFxCorrelations, fVols, fFxVolatilities, fFxRates, fPayoffCcy, fBasketMultiplier, t, u, fResetTime);
        }

        /// <summary>
        /// Get volatility of basket price.
        /// </summary>
        public override VectorInter GetBasketVolatility(double t, Vector spot, Vector strike, double tExpiry)
        {
            return AssetFxBasketReturnsHelperMethods.GetBasketVolatility<FXBasketPricesAndReturnsComponent, IFxRate>(ref fIsResetPriceSet, fAdjustedWeights, strike, this, fBasketMultiplier, t, fResetTime, tExpiry);
        }

        /// <summary>
        /// Returns the default value for the reset date spot price for basket of returns deals.
        /// </summary>
        public override void GetDefaultResetPrice(Vector resetSpotPrice, int componentIndex)
        {
            resetSpotPrice.Assign(fPrices[componentIndex].Get(0.0) / fFxRates[componentIndex].Get(0.0));
        }

        /// <summary>
        /// Gets the reset date spot price for basket of returns deals.
        /// </summary>
        public override void GetResetPrice(Vector resetPrice, int index)
        {
            AssetFxBasketReturnsHelperMethods.GetResetPrice(resetPrice, fPrices[index], fPayoffCcy, fFxRates[index], fResetTime, this[index].IsCompo());
        }

        /// <summary>
        /// Cache all the factors associated with the basket. This should be called in PreValue().
        /// </summary>
        public override void GetFactors(PriceFactorList factors, string payoffCcy, bool needCompoFxVol, bool needQuantoFxVol)
        {
            base.GetFactors(factors, payoffCcy, needCompoFxVol, needQuantoFxVol);
            FxBasketReturnsHelperMethods.InitializeBasketOfReturnWeights(ref fIsResetPriceSet, fAdjustedWeights, fResetTime, fBasketMultiplier, this, fFxRates);
        }

        /// <summary>
        /// Component forward price divided by component spot price.
        /// </summary>
        protected override void GetComponentForwardFactor(Vector forwardFactor, int componentIndex, double t, double tExpiry)
        {
            AssetFxBasketReturnsHelperMethods.GetComponentForwardFactor(forwardFactor, fPrices[componentIndex], fAssetFxCorrelations[componentIndex][componentIndex], fFxRates[componentIndex], fPayoffCcy, fFxVolatilities[componentIndex], fVols[componentIndex], t, fResetTime, tExpiry, this[componentIndex].IsCompo(), fIsResetPriceSet);
        }

        /// <summary>
        /// Component forward price multiplied by weight.
        /// </summary>
        protected override void GetWeightedComponentForwardPrice(Vector vout, int index, double t, double tExpiry)
        {
            AssetFxBasketReturnsHelperMethods.GetWeightedComponentForwardPrice(vout, fAdjustedWeights[index], fPrices[index], fAssetFxCorrelations[index][index], fFxRates[index], fPayoffCcy, fFxVolatilities[index], fVols[index], t, fResetTime, tExpiry, this[index].IsCompo(), fIsResetPriceSet);
        }

        /// <summary>
        /// Get FX Volatility of component.
        /// </summary>
        /// <param name="fxExpiryVol">Input as null vector. If basket of returns future case, returns fx vol at sample date.</param>
        /// <param name="fxResetVol">Input as null vector. If basket of returns future case, returns fx vol at reset date.</param>
        protected override void GetComponentFXVolatility(Vector fxTotalVol, Vector fxExpiryVol, Vector fxResetVol, double t, double tExpiry, int componentIndex)
        {
            if (fIsResetPriceSet)
                base.GetComponentFXVolatility(fxTotalVol, fxExpiryVol, fxResetVol, t, tExpiry, componentIndex);
            else
                BasketReturnsHelperMethods.GetComponentFutureFXVolatility(fxTotalVol, fxExpiryVol, fxResetVol, fFxVolatilities[componentIndex], fResetTime, tExpiry, t);
        }

        /// <summary>
        /// Volatility of component.
        /// </summary>
        /// <param name="expiryVolatility">Null vector that needs to be assigned to component volatility at tExpiry for future case basket of returns.</param>
        /// <param name="resetVolatility">Null vector that needs to be assigned to component volatility at tReset for future case basket of returns.</param>
        /// <remarks>Called with moneyness set to ratio of basket strike to basket spot price.</remarks>
        protected override void GetComponentVolatility(Vector vout, Vector expiryVolatility, Vector resetVolatility, int index, double t, Vector spot, Vector strike, double tExpiry)
        {
            AssetFxBasketReturnsHelperMethods.GetComponentVolatility(vout, expiryVolatility, resetVolatility, spot, strike, fVols[index], t, fResetTime, tExpiry, fIsResetPriceSet);
        }

        /// <summary>
        /// Adjusted weight of component. 
        /// </summary>
        protected override void GetComponentWeight(Vector componentSingleBasketWeight, int assetIndex)
        {
            componentSingleBasketWeight.Assign(fAdjustedWeights[assetIndex]);
        }

        /// <summary>
        /// Covariance of component I and component J.
        /// </summary>
        protected override void GetCovariance(Vector covariance, Vector volatilityI, Vector volatilityJ, Vector fxVolatilityI, Vector fxVolatilityJ, Vector assetExpiryVolatilityI, Vector assetExpiryVolatilityJ, Vector assetResetVolatilityI, Vector assetResetVolatilityJ, Vector fxExpiryVolatilityI, Vector fxExpiryVolatilityJ, Vector fxResetVolatilityI, Vector fxResetVolatilityJ, int firstAssetIndex, int secondAssetIndex, double t, double tExpiry, bool isCompoI, bool isCompoJ)
        {
            if (fIsResetPriceSet || firstAssetIndex == secondAssetIndex)
                base.GetCovariance(covariance, volatilityI, volatilityJ, fxVolatilityI, fxVolatilityJ, assetExpiryVolatilityI, assetExpiryVolatilityJ, assetResetVolatilityI, assetResetVolatilityJ, fxExpiryVolatilityI, fxExpiryVolatilityJ, fxResetVolatilityI, fxResetVolatilityJ, firstAssetIndex, secondAssetIndex, t, tExpiry, isCompoI, isCompoJ);
            else
                FxBasketReturnsHelperMethods.GetCovarianceForBasketReturnsFutureCase(covariance, assetExpiryVolatilityI, assetExpiryVolatilityJ, assetResetVolatilityI, assetResetVolatilityJ, firstAssetIndex, secondAssetIndex, t, tExpiry, fResetTime, fCorrelations);
        }

        /// <summary>
        /// Component spot price or gross return at time t multiplied by units.
        /// </summary>
        protected override void GetWeightedComponentSpotPrice(Vector spotPrice, int componentIndex, double t)
        {
            AssetFxBasketReturnsHelperMethods.GetWeightedComponentSpotPrice(spotPrice, fAdjustedWeights[componentIndex], fPrices[componentIndex], fPayoffCcy, fFxRates[componentIndex], fIsResetPriceSet, this[componentIndex].IsCompo(), t);
        }

        /// <summary>
        /// Get period to calculate volatility.
        /// </summary>
        protected override void GetPeriod(double t, double tExpiry, out double tau)
        {
            if (fIsResetPriceSet)
                base.GetPeriod(t, tExpiry, out tau);
            else
                tau = tExpiry - fResetTime;
        }
    }

    /// <summary>
    /// Specialization of basket pricer.
    /// </summary>
    /// <typeparam name="TCommodityBasketComponent">The type of the commodity basket component.</typeparam>
    [Serializable]
    public class CommodityBasketPricesPricer<TCommodityBasketComponent> : AssetBasketPricer<ICommodityPrice, TCommodityBasketComponent, ICommodityPriceVol>
        where TCommodityBasketComponent : CommodityBasketPricesComponent, new()
    {
        /// <summary>
        /// Initializes a new instance of the CommodityBasketPricesPricer class.
        /// </summary>
        public CommodityBasketPricesPricer(BasketQuantoCompoComponents<TCommodityBasketComponent> other)
            : base(other)
        {
        }
    }

    /// <summary>
    /// Specialization of basket pricer.
    /// </summary>
    /// <typeparam name="TCommodityBasketComponent">The type of the commodity basket component.</typeparam>
    [Serializable]
    public class CommodityBasketPricesForwardPricer<TCommodityBasketComponent> : CommodityBasketPricesPricer<TCommodityBasketComponent>
        where TCommodityBasketComponent : CommodityBasketPricesComponent, new()
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="CommodityBasketPricesForwardPricer{TCommodityBasketComponent}"/> class.
        /// </summary>
        /// <param name="other">The other.</param>
        public CommodityBasketPricesForwardPricer(BasketQuantoCompoComponents<TCommodityBasketComponent> other)
            : base(other)
        {
        }

        /// <summary>
        /// Returns true only if component is a Quanto type.
        /// </summary>
        /// <remarks>
        /// Forward and swap basket components need volatility only to perform quanto adjustment of quanto components.
        /// </remarks>
        protected override bool NeedVol(TCommodityBasketComponent component)
        {
            return fPayoffCcy.FactorCurrency() != component.Currency && component.Payoff_Type == PayoffType.Quanto;
        }
    }

    /// <summary>
    /// Specialization of basket pricer.
    /// </summary>
    [Serializable]
    public class CommodityBasketReturnsPricer : CommodityBasketPricesPricer<CommodityBasketPricesAndReturnsComponent>
    {
        protected Vector[] fAdjustedWeights = null;
        protected double fResetTime = 0.0;
        protected double fBasketMultiplier = 1.0;
        protected bool fIsResetPriceSet = false;

        /// <summary>
        /// Initializes a new instance of the CommodityBasketReturnsPricer class.
        /// </summary>
        public CommodityBasketReturnsPricer(CommodityBasketPricesAndReturns other, double baseDate)
            : base(other)
        {
            fResetTime              = CalcUtils.DaysToYears(other.Reset_Date - baseDate);
            fAdjustedWeights    = new Vector[other.GetBasketComponentsList().Count];
            fBasketMultiplier   = other.Basket_Multiplier;
        }

        /// <summary>
        /// Basket spot price at time t.
        /// </summary>
        public override void SpotPrice(Vector spotPrice, double t)
        {
            AssetFxBasketReturnsHelperMethods.SpotPrice<CommodityBasketPricesAndReturnsComponent, ICommodityPrice>(spotPrice, ref fIsResetPriceSet, fAdjustedWeights, this, fPrices, fFxRates, fPayoffCcy, fBasketMultiplier, t, fResetTime);
        }

        /// <summary>
        /// Basket forward price divided by basket spot price.
        /// </summary>
        public override void ForwardFactor(Vector forwardFactor, double t, double u)
        {
            AssetFxBasketReturnsHelperMethods.ForwardFactor<CommodityBasketPricesAndReturnsComponent, ICommodityPrice>(forwardFactor, ref fIsResetPriceSet, fAdjustedWeights, fPrices, this, fAssetFxCorrelations, fVols, fFxVolatilities, fFxRates, fPayoffCcy, fBasketMultiplier, t, u, fResetTime);
        }

        /// <summary>
        /// Get volatility of basket price.
        /// </summary>
        public override VectorInter GetBasketVolatility(double t, Vector spot, Vector strike, double tExpiry)
        {
            return AssetFxBasketReturnsHelperMethods.GetBasketVolatility<CommodityBasketPricesAndReturnsComponent, ICommodityPrice>(ref fIsResetPriceSet, fAdjustedWeights, strike, this, fBasketMultiplier, t, fResetTime, tExpiry);
        }

        /// <summary>
        /// Returns the default value for the reset date spot price for basket of returns deals.
        /// </summary>
        public override void GetDefaultResetPrice(Vector resetSpotPrice, int componentIndex)
        {
            AssetBasketReturnsHelperMethods.SetDefaultResetAssetPrice<CommodityBasketPricesAndReturnsComponent>(resetSpotPrice, fPrices[componentIndex], this[componentIndex], fPayoffCcy, fFxRates[componentIndex]);
        }

        /// <summary>
        /// Gets the reset date spot price for basket of returns deals.
        /// </summary>
        public override void GetResetPrice(Vector resetPrice, int index)
        {
            AssetFxBasketReturnsHelperMethods.GetResetPrice(resetPrice, fPrices[index], fPayoffCcy, fFxRates[index], fResetTime, this[index].IsCompo());
        }

        /// <summary>
        /// Cache all the factors associated with the basket. This should be called in PreValue().
        /// </summary>
        public override void GetFactors(PriceFactorList factors, string payoffCcy, bool needCompoFxVol, bool needQuantoFxVol)
        {
            base.GetFactors(factors, payoffCcy, needCompoFxVol, needQuantoFxVol);
            QuantoCompoBasketReturnsHelperMethods.InitializeBasketOfReturnWeights(ref fIsResetPriceSet, fAdjustedWeights,
                fResetTime, fBasketMultiplier, this, fFxRates, fPayoffCcy);
        }

        /// <summary>
        /// Component forward price divided by component spot price.
        /// </summary>
        protected override void GetComponentForwardFactor(Vector forwardFactor, int componentIndex, double t, double tExpiry)
        {
            AssetFxBasketReturnsHelperMethods.GetComponentForwardFactor(forwardFactor, fPrices[componentIndex], fAssetFxCorrelations[componentIndex][componentIndex], fFxRates[componentIndex], fPayoffCcy, fFxVolatilities[componentIndex], fVols[componentIndex], t, fResetTime, tExpiry, this[componentIndex].IsCompo(), fIsResetPriceSet);
        }

        /// <summary>
        /// Component forward price multiplied by weight.
        /// </summary>
        protected override void GetWeightedComponentForwardPrice(Vector vout, int index, double t, double tExpiry)
        {
            AssetFxBasketReturnsHelperMethods.GetWeightedComponentForwardPrice(vout, fAdjustedWeights[index], fPrices[index], fAssetFxCorrelations[index][index], fFxRates[index], fPayoffCcy, fFxVolatilities[index], fVols[index], t, fResetTime, tExpiry, this[index].IsCompo(), fIsResetPriceSet);
        }

        /// <summary>
        /// Get FX Volatility of component.
        /// </summary>
        /// <param name="fxExpiryVol">Input as null vector. If basket of returns future case, returns fx vol at sample date.</param>
        /// <param name="fxResetVol">Input as null vector. If basket of returns future case, returns fx vol at reset date.</param>
        protected override void GetComponentFXVolatility(Vector fxTotalVol, Vector fxExpiryVol, Vector fxResetVol, double t, double tExpiry, int componentIndex)
        {
            if (fIsResetPriceSet)
                base.GetComponentFXVolatility(fxTotalVol, fxExpiryVol, fxResetVol, t, tExpiry, componentIndex);
            else
                BasketReturnsHelperMethods.GetComponentFutureFXVolatility(fxTotalVol, fxExpiryVol, fxResetVol, fFxVolatilities[componentIndex], fResetTime, tExpiry, t);
        }

        /// <summary>
        /// Volatility of component.
        /// </summary>
        /// <param name="expiryVolatility">Null vector that needs to be assigned to component volatility at tExpiry for future case basket of returns.</param>
        /// <param name="resetVolatility">Null vector that needs to be assigned to component volatility at tReset for future case basket of returns.</param>
        /// <remarks>Called with moneyness set to ratio of basket strike to basket spot price.</remarks>
        protected override void GetComponentVolatility(Vector vout, Vector expiryVolatility, Vector resetVolatility, int index, double t, Vector spot, Vector strike, double tExpiry)
        {
            AssetFxBasketReturnsHelperMethods.GetComponentVolatility(vout, expiryVolatility, resetVolatility, spot, strike, fVols[index], t, fResetTime, tExpiry, fIsResetPriceSet);
        }

        /// <summary>
        /// Adjusted weight of component. 
        /// </summary>
        protected override void GetComponentWeight(Vector componentSingleBasketWeight, int assetIndex)
        {
            componentSingleBasketWeight.Assign(fAdjustedWeights[assetIndex]);
        }

        /// <summary>
        /// Covariance of component I and component J.
        /// </summary>
        protected override void GetCovariance(Vector covariance, Vector volatilityI, Vector volatilityJ, Vector fxVolatilityI, Vector fxVolatilityJ, Vector assetExpiryVolatilityI, Vector assetExpiryVolatilityJ, Vector assetResetVolatilityI, Vector assetResetVolatilityJ, Vector fxExpiryVolatilityI, Vector fxExpiryVolatilityJ, Vector fxResetVolatilityI, Vector fxResetVolatilityJ, int firstAssetIndex, int secondAssetIndex, double t, double tExpiry, bool isCompoI, bool isCompoJ)
        {
            if (fIsResetPriceSet || firstAssetIndex == secondAssetIndex)
                base.GetCovariance(covariance, volatilityI, volatilityJ, fxVolatilityI, fxVolatilityJ, assetExpiryVolatilityI, assetExpiryVolatilityJ, assetResetVolatilityI, assetResetVolatilityJ, fxExpiryVolatilityI, fxExpiryVolatilityJ, fxResetVolatilityI, fxResetVolatilityJ, firstAssetIndex, secondAssetIndex, t, tExpiry, isCompoI, isCompoJ);
            else
                QuantoCompoBasketReturnsHelperMethods.GetCovarianceForBasketReturnsFutureCase(covariance, assetExpiryVolatilityI, assetExpiryVolatilityJ, assetResetVolatilityI, assetResetVolatilityJ, fxExpiryVolatilityI, fxExpiryVolatilityJ, fxResetVolatilityI, fxResetVolatilityJ, firstAssetIndex, secondAssetIndex, t, tExpiry, fResetTime, isCompoI, isCompoJ, fCorrelations, fAssetFxCorrelations, fFxFxCorrelations, this);
        }

        /// <summary>
        /// Component spot price or gross return at time t multiplied by units.
        /// </summary>
        protected override void GetWeightedComponentSpotPrice(Vector spotPrice, int componentIndex, double t)
        {
            AssetFxBasketReturnsHelperMethods.GetWeightedComponentSpotPrice(spotPrice, fAdjustedWeights[componentIndex], fPrices[componentIndex], fPayoffCcy, fFxRates[componentIndex], fIsResetPriceSet, this[componentIndex].IsCompo(), t);
        }

        /// <summary>
        /// Get period to calculate volatility.
        /// </summary>
        protected override void GetPeriod(double t, double tExpiry, out double tau)
        {
            if (fIsResetPriceSet)
                base.GetPeriod(t, tExpiry, out tau);
            else
                tau = tExpiry - fResetTime;
        }
    }

    /// <summary>
    /// Class that contains the dummy basket price factors.
    /// </summary>
    /// <remarks>These classes are only used by valuation models and deal helpers.</remarks>
    [Serializable]
    public abstract class BasketValuation
    {
        /// <summary>
        /// Dummy price factor which holds a pointer to an Equity Basket pricer and refers back to it for
        /// both spot price and yield requests.
        /// </summary>
        [Serializable]
        [NoRateFixingsAttribute]
        protected internal class EquityBasketPrice : EquityPrice
        {
            private IAssetFXBasketPricer fBasketPricer; // cache a pointer to the basket

            /// <summary>
            /// Initializes a new instance of the EquityBasketPrice class.
            /// </summary>
            public EquityBasketPrice(IAssetFXBasketPricer basketPricer)
            {
                fBasketPricer = basketPricer;
            }

            /// <summary>
            /// EquityBasketPrice(IAssetFXBasketPricer) should always be used.
            /// </summary>
            private EquityBasketPrice()
            {
            }

            /// <summary>
            /// Gets the number of scenarios in the simulation.
            /// </summary>
            protected override int NumScenarios
            {
                get { return fBasketPricer.NumScenarios; }
            }

            /// <inheritdoc />
            public override void CopyTo(IBaseFactor to)
            {
                base.CopyTo(to);

                var obj = (EquityBasketPrice)to;

                // Properties

                // Fields
                obj.fBasketPricer = this.fBasketPricer;
            }

            /// <summary>
            /// Get the vector of base currency equity basket prices at t.
            /// </summary>
            public override void GetValue(Vector vout, double t)
            {
                fBasketPricer.SpotPrice(vout, t);
            }

            /// <summary>
            /// Forward factor calculation.
            /// </summary>
            /// <remarks>
            /// ForwardPrice(t, u) / SpotPrice(t), 
            /// where the forward price and the spot price are in the currency of the payoffFxRate argument,
            /// or domestic currency if the FxRate argument is null.
            /// </remarks>
            public override void ForwardFactor(Vector forwardFactor, double t, double u, IFxRate payoffFxRate)
            {
                fBasketPricer.ForwardFactor(forwardFactor, t, u);
            }

            /// <summary>
            /// Gets the accrued dividends.
            /// </summary>
            /// <param name="quantoAdjustForwardPrice">Not used for equity baskets. Equity baskets perform their own quanto adjustments.</param>
            /// <param name="tAccrualStart">The time in years from the base date to the start of the dividend accrual period. Must be less than the current valuation date.</param>
            /// <param name="t">The time in years from the base date to the current valuation date.</param>
            /// <param name="tPay">The time in years from the base date to the payment date of the accrued dividends.</param>
            /// <param name="knownRealizedDividends">The amount of known realized dividends accrued before the base date. The PV of these known realized dividends is obtained assuming they are  reinvested in the basket at the basket forecast (or repo) rate until payment.</param>
            /// <param name="payoffType">Not used for baskets.</param>
            /// <param name="equityVol">Not used for baskets.</param>
            /// <param name="equityFxRate">Not used for baskets.</param>
            /// <param name="accruedDividends">The vector in which the accrued dividends will be stored.</param>
            /// <remarks>
            /// In calculating accrued dividends, this method assumes continuous reinvestment of each basket component's accrued dividends at that basket component's forecast rate. If tPay > t, this method returns the undiscounted value of the dividends (which accrued between tAccrualStart and t) at tPay. The undiscounted value of the accrued dividends assumes reinvestment of each basket component's dividends at that basket component's forecast rate from t to tPay.
            /// </remarks>
            public override void GetAccruedDividends(QuantoAdjustForwardPrice quantoAdjustForwardPrice, double tAccrualStart, double t, double tPay, double knownRealizedDividends, PayoffType payoffType, EquityPriceVol equityVol, IFxRate equityFxRate, Vector accruedDividends)
            {
                ((EquityBasketPricesPricer<EquityBasketPricesComponent>)fBasketPricer).GetAccruedBasketDividends(tAccrualStart, t, tPay, knownRealizedDividends, accruedDividends);
            }

            /// <summary>
            /// Gets the equivalent interest rate discount factor used to calculate ForwardFactor(t, u, fxRate) for the basket.
            /// </summary>
            /// <remarks>
            /// In the single asset case, the asset repo (or forward project) rate is the rate used to project the forward value of the asset + dividends.
            /// The basket repo (or forward projection) rate is therefore rate we use to project the forward value of the basket + basket dividends.
            /// Noting in general t is less than tStart, in the single case, Forward value of asset + dividends accrued between tStart and tEnd  = F_asset(t,tStart) / D_repo(tStart, tEnd).
            /// In the basket case, we must therefore define D_basketRepo via the equation: Forward value of basket + basket dividends accrued between tStart and tEnd = F_basket(t,tStart) / D_basketRepo(tStart,tEnd).
            /// But Forward value of basket + basket dividends between tStart and tEnd = \sum_i componentWeight_i * (forward value of asset_i + dividends_i between tStart and tEnd).
            /// Therefore, D_basketRepo(tStart, tEnd) = F_basket(t,tStart) / [\sum_i componentWeight_i * (Forward value of asset_i + dividends_i between tStart and tEnd)]
            /// </remarks>
            public VectorInter GetBasketRepoDiscountFactor(double t, double tStart, double tEnd)
            {
                return ((EquityBasketPricesPricer<EquityBasketPricesComponent>)fBasketPricer).GetBasketRepoDiscountFactor(t, tStart, tEnd);
            }
        }

        /// <summary>
        /// Dummy price factor which holds a pointer to an Equity Basket pricer and refers back to it for
        /// volatility requests.
        /// </summary>
        [Serializable]
        protected internal class EquityBasketVol : EquityPriceVol
        {
            private IAssetFXBasketPricer fBasketPricer; // cache a pointer to the basket pricer

            /// <summary>
            /// Initializes a new instance of the EquityBasketVol class.
            /// </summary>
            public EquityBasketVol(IAssetFXBasketPricer basketPricer)
            {
                fBasketPricer = basketPricer;
            }

            /// <summary>
            /// EquityBasketVol(IAssetFXBasketPricer) should always be used.
            /// </summary>
            private EquityBasketVol()
            {
            }

            /// <summary>
            /// Gets the number of scenarios in the simulation.
            /// </summary>
            protected override int NumScenarios
            {
                get { return fBasketPricer.NumScenarios; }
            }

            /// <inheritdoc />
            public override void CopyTo(IBaseFactor to)
            {
                base.CopyTo(to);

                var obj = (EquityBasketVol)to;

                // Properties

                // Fields
                obj.fBasketPricer = this.fBasketPricer;
            }

            /// <summary>
            /// Returns a VectorInter with Vector member V set to the vector of basket volatilities.
            /// </summary>
            public override VectorInter Get(double t, Vector spot, Vector strike, double tExpiry)
            {
                return fBasketPricer.GetBasketVolatility(t, spot, strike, tExpiry);
            }
        }

        /// <summary>
        /// Dummy price factor which holds a pointer to an Fx Basket pricer and refers back to it for
        /// both spot price and yield requests.
        /// </summary>
        [Serializable]
        [NoRateFixingsAttribute]
        protected internal class FxBasketPrice : FxRate
        {
            private IAssetFXBasketPricer fBasketPricer = null; // cache a pointer to the basket

            /// <summary>
            /// Initializes a new instance of the FxBasketPrice class.
            /// </summary>
            public FxBasketPrice(IAssetFXBasketPricer basketPricer)
            {
                fBasketPricer = basketPricer;
            }

            /// <summary>
            /// FxBasketPrice(IAssetFXBasketPricer) should always be used.
            /// </summary>
            private FxBasketPrice()
            {
            }

            /// <summary>
            /// Gets the number of scenarios in the simulation.
            /// </summary>
            protected override int NumScenarios
            {
                get { return fBasketPricer.NumScenarios; }
            }

            /// <inheritdoc />
            public override void CopyTo(IBaseFactor to)
            {
                base.CopyTo(to);

                var obj = (FxBasketPrice)to;

                // Properties

                // Fields
                obj.fBasketPricer = this.fBasketPricer;
            }

            /// <summary>
            /// Get the vector of base currency FX basket prices at t.
            /// </summary>
            public override void GetValue(Vector vout, double t)
            {
                fBasketPricer.SpotPrice(vout, t);
            }

            /// <summary>
            /// Forward factor calculation.
            /// </summary>
            /// <remarks>
            /// ForwardPrice(t, u) / SpotPrice(t), 
            /// where the forward price and the spot price are in the currency of the payoffFxRate argument,
            /// or domestic currency if the FxRate argument is null.
            /// </remarks>
            public override void ForwardFactor(Vector forwardFactor, double t, double u, IFxRate payoffFxRate)
            {
                fBasketPricer.ForwardFactor(forwardFactor, t, u);
            }
        }

        /// <summary>
        /// Dummy price factor which holds a pointer to an Fx Basket pricer and refers back to it for
        /// volatility requests.
        /// </summary>
        [Serializable]
        protected internal class FxBasketVol : FXVolHelper
        {
            private IAssetFXBasketPricer fBasketPricer = null; // cache a pointer to the basket

            /// <summary>
            /// Initializes a new instance of the FxBasketVol class.
            /// </summary>
            public FxBasketVol(IAssetFXBasketPricer basketPricer)
            {
                fBasketPricer = basketPricer;
            }

            /// <summary>
            /// FxBasketVol(IAssetFXBasketPricer) should always be used.
            /// </summary>
            private FxBasketVol()
            {
            }

            /// <summary>
            /// Gets the number of scenarios in the simulation.
            /// </summary>
            public override int NumScenarios
            {
                get { return fBasketPricer.NumScenarios; }
            }

            /// <summary>
            /// Returns a VectorInter with Vector member V set to the vector of basket volatilities.
            /// </summary>
            public override VectorInter Get(double t, Vector spot, Vector strike, double tExpiry)
            {
                return fBasketPricer.GetBasketVolatility(t, spot, strike, tExpiry);
            }
        }

        /// <summary>
        /// Dummy price factor which holds a pointer to an Energy Basket pricer and refers back to it.
        /// </summary>
        [Serializable]
        [NoRateFixingsAttribute]
        protected internal class EnergyBasketPrice : ReferencePrice
        {
            private IEnergyBasketPricer fBasketPricer = null; // cache a pointer to the basket

            /// <summary>
            /// Initializes a new instance of the EnergyBasketPrice class.
            /// </summary>
            public EnergyBasketPrice(IEnergyBasketPricer basketPricer)
            {
                fBasketPricer = basketPricer;
            }

            /// <summary>
            /// EnergyBasketPrice(IEnergyBasketPricer) should always be used.
            /// </summary>
            private EnergyBasketPrice()
            {
            }

            /// <inheritdoc />
            public override void CopyTo(IBaseFactor to)
            {
                base.CopyTo(to);

                var obj = (EnergyBasketPrice)to;

                // Properties

                // Fields
                obj.fBasketPricer = this.fBasketPricer;
            }

            /// <summary>
            /// Returns a VectorInter with Vector member V set to the vector of basket prices.
            /// </summary>
            public override VectorInter Get(double now, TDate sampleDate, int offset)
            {
                return fBasketPricer.GetBasketPrice(now, sampleDate);
            }

            /// <summary>
            /// Get the vector of base currency energy basket prices at t.
            /// </summary>
            public override void GetValue(Vector vout, double now, TDate sampleDate, int offset)
            {
                fBasketPricer.GetBasketPrice(vout, now, sampleDate);
            }

            /// <summary>
            /// Get the vector of base currency energy basket prices at t.
            /// </summary>
            /// <param name="priceBreakdown">This represents the breakdown of the reference prices (such as the base curve and spreads). </param>
            public override void GetValue(Vector vout, double now, TDate sampleDate, int offset, Vector[] priceBreakdown)
            {
                fBasketPricer.GetBasketPrice(vout, now, sampleDate, priceBreakdown);
            }
        }

        /// <summary>
        /// Dummy price factor which holds a pointer to an Energy Basket pricer and refers back to it for
        /// volatility requests.
        /// </summary>
        [Serializable]
        protected internal class EnergyBasketVol : ReferenceVol
        {
            private IEnergyBasketPricer fBasketPricer = null; // cache a pointer to the basket pricer

            /// <summary>
            /// Initializes a new instance of the EnergyBasketVol class.
            /// </summary>
            public EnergyBasketVol(IEnergyBasketPricer basketPricer)
            {
                fBasketPricer = basketPricer;
            }

            /// <summary>
            /// EnergyBasketVol(IEnergyBasketPricer) should always be used.
            /// </summary>
            private EnergyBasketVol()
            {
            }

            /// <inheritdoc />
            public override void CopyTo(IBaseFactor to)
            {
                base.CopyTo(to);

                var obj = (EnergyBasketVol)to;

                // Properties

                // Fields
                obj.fBasketPricer = this.fBasketPricer;
            }

            /// <summary>
            /// Get the vector of base currency energy basket prices at t.
            /// </summary>
            /// <param name="priceBreakdown">This represents the breakdown of the reference prices (such as the base curve and spreads). </param>
            public override void GetValue(Vector vout, double t, TDate sampleDate, int offset, double tSample, Vector[] priceBreakdown, double strike)
            {
                fBasketPricer.GetBasketVolatility(vout, t, sampleDate, tSample, priceBreakdown, strike);
            }

            /// <summary>
            /// Get the vector of base currency energy basket prices at t.
            /// </summary>
            /// <param name="priceBreakdown">This represents the breakdown of the reference prices (such as the base curve and spreads). </param>
            public override void GetValue(Vector vout, double t, TDate sampleDate, int offset, double tSample, Vector[] priceBreakdown, Vector strike)
            {
                fBasketPricer.GetBasketVolatility(vout, t, sampleDate, tSample, priceBreakdown, strike);
            }
        }

        /// <summary>
        /// Dummy price factor which holds a pointer to a Commodity Basket pricer and refers back to it for
        /// both spot price and yield requests.
        /// </summary>
        [Serializable]
        [NoRateFixingsAttribute]
        protected internal class CommodityBasketPrice : CommodityPrice
        {
            private IAssetFXBasketPricer fBasketPricer = null; // cache a pointer to the basket

            /// <summary>
            /// Initializes a new instance of the CommodityBasketPrice class.
            /// </summary>
            public CommodityBasketPrice(IAssetFXBasketPricer basketPricer)
            {
                fBasketPricer = basketPricer;
            }

            /// <summary>
            /// CommodityBasketPrice(IAssetFXBasketPricer) should always be used.
            /// </summary>
            private CommodityBasketPrice()
            {
            }

            /// <summary>
            /// Gets the number of scenarios in the simulation.
            /// </summary>
            protected override int NumScenarios
            {
                get { return fBasketPricer.NumScenarios; }
            }

            /// <inheritdoc />
            public override void CopyTo(IBaseFactor to)
            {
                base.CopyTo(to);

                var obj = (CommodityBasketPrice)to;

                // Properties

                // Fields
                obj.fBasketPricer = this.fBasketPricer;
            }

            /// <summary>
            /// Get the vector of base currency commodity basket prices at t.
            /// </summary>
            public override void GetValue(Vector vout, double t)
            {
                fBasketPricer.SpotPrice(vout, t);
            }

            /// <summary>
            /// Forward factor calculation.
            /// </summary>
            /// <remarks>
            /// ForwardPrice(t, u) / SpotPrice(t), 
            /// where the forward price and the spot price are in the currency of the payoffFxRate argument,
            /// or domestic currency if the FxRate argument is null.
            /// </remarks>
            public override void ForwardFactor(Vector forwardFactor, double t, double u, IFxRate payoffFxRate)
            {
                fBasketPricer.ForwardFactor(forwardFactor, t, u);
            }
        }

        /// <summary>
        /// Dummy price factor which holds a pointer to a Commodity Basket pricer and refers back to it for
        /// volatility requests.
        /// </summary>
        [Serializable]
        protected internal class CommodityBasketVol : CommodityPriceVol
        {
            private IAssetFXBasketPricer fBasketPricer = null; // cache a pointer to the basket pricer

            /// <summary>
            /// Initializes a new instance of the CommodityBasketVol class.
            /// </summary>
            public CommodityBasketVol(IAssetFXBasketPricer basketPricer)
            {
                fBasketPricer = basketPricer;
            }

            /// <summary>
            /// CommodityBasketVol(IAssetFXBasketPricer) should always be used.
            /// </summary>
            private CommodityBasketVol()
            {
            }

            /// <summary>
            /// Gets the number of scenarios in the simulation.
            /// </summary>
            protected override int NumScenarios
            {
                get { return fBasketPricer.NumScenarios; }
            }

            /// <inheritdoc />
            public override void CopyTo(IBaseFactor to)
            {
                base.CopyTo(to);

                var obj = (CommodityBasketVol)to;

                // Properties

                // Fields
                obj.fBasketPricer = this.fBasketPricer;
            }

            /// <summary>
            /// Returns a VectorInter with Vector member V set to the vector of basket volatilities.
            /// </summary>
            public override VectorInter Get(double t, Vector spot, Vector strike, double tExpiry)
            {
                return fBasketPricer.GetBasketVolatility(t, spot, strike, tExpiry);
            }
        }
    }
}
