using System.Collections.Generic;
using System.Xml.Serialization;
using LmpClient.Extensions;
using LmpCommon.Xml;
using UniLinq;

namespace LmpClient.ModuleStore.Structures
{
    public class ModuleDefinition
    {
        [XmlComment(Value = "Module that we are modifying")]
        public string ModuleName { get; set; }

        [XmlComment(Value = "Fields to sync")]
        public List<FieldDefinition> Fields { get; set; } = new List<FieldDefinition>();

        [XmlComment(Value = "Methods to sync")]
        public List<MethodDefinition> Methods { get; set; } = new List<MethodDefinition>();

        [XmlIgnore]
        public Dictionary<string, FieldDefinition> CustomizedFields { get; private set; } = new Dictionary<string, FieldDefinition>();

        [XmlIgnore]
        public Dictionary<string, MethodDefinition> CustomizedMethods { get; private set; } = new Dictionary<string, MethodDefinition>();

        public void Init()
        {
            CustomizedFields = (Fields ?? new List<FieldDefinition>())
                .Where(f => f != null && !string.IsNullOrEmpty(f.FieldName))
                .DistinctBy(f => f.FieldName)
                .ToDictionary(f => f.FieldName, f => f);
            CustomizedMethods = (Methods ?? new List<MethodDefinition>())
                .Where(m => m != null && !string.IsNullOrEmpty(m.MethodName))
                .DistinctBy(m => m.MethodName)
                .ToDictionary(m => m.MethodName, m => m);
        }

        public void MergeWith(ModuleDefinition other)
        {
            if (other == null) return;

            if (Fields == null) Fields = new List<FieldDefinition>();
            if (Methods == null) Methods = new List<MethodDefinition>();

            if (other.Fields != null)
            {
                foreach (var field in other.Fields)
                {
                    if (field != null && !string.IsNullOrEmpty(field.FieldName))
                    {
                        Fields.Add(new FieldDefinition
                        {
                            FieldName = field.FieldName,
                            MaxIntervalInMs = field.MaxIntervalInMs
                        });
                    }
                }
            }

            if (other.Methods != null)
            {
                foreach (var method in other.Methods)
                {
                    if (method != null && !string.IsNullOrEmpty(method.MethodName))
                    {
                        Methods.Add(new MethodDefinition
                        {
                            MethodName = method.MethodName
                        });
                    }
                }
            }

            Init();
        }

        public ModuleDefinition CloneFor(string moduleName)
        {
            var clone = new ModuleDefinition
            {
                ModuleName = moduleName,
                Fields = new List<FieldDefinition>(),
                Methods = new List<MethodDefinition>()
            };
            clone.MergeWith(this);
            return clone;
        }
    }
}
