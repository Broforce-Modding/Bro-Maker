using System;

namespace BroMakerLib
{
    public class HeroPresetAttribute : CustomObjectPresetAttribute
    {
        public HeroType baseType;

        /// <summary>Registers the class as the hero preset `name`, on the vanilla prefab of the nearest base class whose `[HeroPreset]` names a `HeroType`.</summary>
        public HeroPresetAttribute(string name) : base(name)
        {
            baseType = HeroType.None;
        }

        /// <summary>Registers the class as the hero preset `name`, on the vanilla prefab of `baseType`.</summary>
        public HeroPresetAttribute(string name, HeroType baseType) : base(name)
        {
            if (baseType == HeroType.None || baseType == HeroType.Random || baseType == HeroType.TankBroTank || baseType == HeroType.Final)
            {
                throw new Exception($"Can't assign HeroType of type {baseType}");
            }
            this.baseType = baseType;
        }
    }
}
