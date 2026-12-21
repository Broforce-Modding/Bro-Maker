using System;

namespace BroMakerLib
{
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
    public abstract class CustomObjectPresetAttribute : Attribute
    {
        public string name;

        protected CustomObjectPresetAttribute(string name)
        {
            this.name = name;
        }
    }
}
